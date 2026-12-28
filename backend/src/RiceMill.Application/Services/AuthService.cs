using Microsoft.EntityFrameworkCore;
using RiceMill.Application.Common;
using RiceMill.Domain;

namespace RiceMill.Application.Services;

public class AuthService(IAppDbContext db, IPasswordHasher hasher, ITokenService tokens, OtpService otp, IGoogleTokenValidator google,
    AuditService audit, ICurrentUser current)
{
    public static string Normalize(string email) => (email ?? "").Trim().ToLowerInvariant();

    public async Task<AuthResponse> RegisterAsync(RegisterRequest r, CancellationToken ct)
    {
        var email = Normalize(r.Email);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user is { EmailVerified: true }) throw new ConflictException("An account with this email already exists. Please sign in.");
        if (user == null)
        {
            user = new User { Email = email };
            db.Users.Add(user);
        }
        user.FullName = r.FullName.Trim();
        user.Phone = r.Phone?.Trim();
        user.PasswordHash = hasher.Hash(r.Password);
        await db.SaveChangesAsync(ct);
        await otp.IssueAsync(user, OtpPurpose.EmailVerification, ct);
        return new AuthResponse(null, null, null, RequiresEmailVerification: true, Message: $"We sent a 6-digit code to {email}.");
    }

    public async Task<AuthOutcome> VerifyEmailAsync(VerifyOtpRequest r, CancellationToken ct)
    {
        var user = await FindAsync(r.Email, ct) ?? throw new AppException("Invalid code.");
        await otp.VerifyAsync(user, OtpPurpose.EmailVerification, r.Code, ct);
        user.EmailVerified = true;
        await db.SaveChangesAsync(ct);
        return await IssueAsync(user, ct);
    }

    public async Task ResendOtpAsync(ResendOtpRequest r, CancellationToken ct)
    {
        var user = await FindAsync(r.Email, ct);
        if (user == null) return; // do not reveal account existence
        switch (r.Purpose)
        {
            case OtpPurpose.EmailVerification when !user.EmailVerified:
            case OtpPurpose.PasswordReset:
                await otp.IssueAsync(user, r.Purpose, ct);
                break;
            case OtpPurpose.AdminLogin:
                // Only re-sendable if a pending admin challenge exists (issued after a correct password)
                var pending = await db.OtpCodes.AnyAsync(o => o.UserId == user.Id && o.Purpose == OtpPurpose.AdminLogin && o.ConsumedAt == null && o.ExpiresAt > DateTime.UtcNow, ct);
                if (pending) await otp.IssueAsync(user, r.Purpose, ct);
                break;
        }
    }

    public async Task<AuthOutcome> LoginAsync(LoginRequest r, CancellationToken ct)
    {
        var user = await FindAsync(r.Email, ct);
        if (user?.PasswordHash == null || !hasher.Verify(r.Password, user.PasswordHash))
            throw new UnauthorizedException("Invalid email or password.");
        if (user.IsBlocked) throw new ForbiddenException("Your account has been blocked. Please contact the mill.");
        if (!user.EmailVerified)
        {
            try { await otp.IssueAsync(user, OtpPurpose.EmailVerification, ct); } catch (TooManyRequestsException) { }
            return new AuthOutcome(new AuthResponse(null, null, null, RequiresEmailVerification: true, Message: "Please verify your email. We sent you a code."), null);
        }
        return await CompleteLoginAsync(user, ct);
    }

    public async Task<AuthOutcome> GoogleLoginAsync(GoogleLoginRequest r, CancellationToken ct)
    {
        var info = await google.ValidateAsync(r.IdToken, ct);
        if (!info.EmailVerified) throw new UnauthorizedException("Google account email is not verified.");
        var email = Normalize(info.Email);
        var user = await db.Users.FirstOrDefaultAsync(u => u.GoogleSubject == info.Subject, ct)
                   ?? await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user == null)
        {
            user = new User { Email = email, FullName = info.Name, GoogleSubject = info.Subject, AvatarUrl = info.Picture, EmailVerified = true };
            db.Users.Add(user);
        }
        else
        {
            user.GoogleSubject ??= info.Subject;
            user.EmailVerified = true;
            if (string.IsNullOrEmpty(user.AvatarUrl)) user.AvatarUrl = info.Picture;
        }
        if (user.IsBlocked) throw new ForbiddenException("Your account has been blocked. Please contact the mill.");
        await db.SaveChangesAsync(ct);
        return await CompleteLoginAsync(user, ct);
    }

    private async Task<AuthOutcome> CompleteLoginAsync(User user, CancellationToken ct)
    {
        if (user.Role == UserRole.Admin && user.RequireAdminOtp)
        {
            await otp.IssueAsync(user, OtpPurpose.AdminLogin, ct);
            return new AuthOutcome(new AuthResponse(null, null, null, RequiresOtp: true, Message: "Admin step-up: enter the code sent to your email."), null);
        }
        return await IssueAsync(user, ct);
    }

    public async Task<AuthOutcome> VerifyAdminOtpAsync(VerifyOtpRequest r, CancellationToken ct)
    {
        var user = await FindAsync(r.Email, ct) ?? throw new AppException("Invalid code.");
        if (user.Role != UserRole.Admin || user.IsBlocked) throw new AppException("Invalid code.");
        await otp.VerifyAsync(user, OtpPurpose.AdminLogin, r.Code, ct);
        return await IssueAsync(user, ct);
    }

    public async Task<AuthOutcome> RefreshAsync(string? rawToken, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(rawToken)) throw new UnauthorizedException("No session.");
        var hash = tokens.HashToken(rawToken);
        var token = await db.RefreshTokens.Include(t => t.User).FirstOrDefaultAsync(t => t.TokenHash == hash, ct)
                    ?? throw new UnauthorizedException("Invalid session.");
        if (token.RevokedAt != null)
        {
            // Reuse of a rotated token => possible theft. Revoke the whole family for this user.
            var active = await db.RefreshTokens.Where(t => t.UserId == token.UserId && t.RevokedAt == null).ToListAsync(ct);
            foreach (var t in active) t.RevokedAt = DateTime.UtcNow;
            audit.Record("RefreshTokenReuseDetected", "User", token.UserId.ToString());
            await db.SaveChangesAsync(ct);
            throw new UnauthorizedException("Session expired. Please sign in again.");
        }
        if (token.ExpiresAt < DateTime.UtcNow || token.User == null || token.User.IsBlocked)
            throw new UnauthorizedException("Session expired. Please sign in again.");

        var outcome = await IssueAsync(token.User, ct, replacing: token);
        return outcome;
    }

    public async Task LogoutAsync(string? rawToken, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(rawToken)) return;
        var hash = tokens.HashToken(rawToken);
        var token = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token is { RevokedAt: null })
        {
            token.RevokedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task ForgotPasswordAsync(ForgotPasswordRequest r, CancellationToken ct)
    {
        var user = await FindAsync(r.Email, ct);
        if (user == null || user.IsBlocked) return;
        try { await otp.IssueAsync(user, OtpPurpose.PasswordReset, ct); } catch (TooManyRequestsException) { }
    }

    public async Task ResetPasswordAsync(ResetPasswordRequest r, CancellationToken ct)
    {
        var user = await FindAsync(r.Email, ct) ?? throw new AppException("Invalid code.");
        await otp.VerifyAsync(user, OtpPurpose.PasswordReset, r.Code, ct);
        user.PasswordHash = hasher.Hash(r.NewPassword);
        user.EmailVerified = true;
        await RevokeAllAsync(user.Id, ct);
        audit.Record("PasswordReset", "User", user.Id.ToString());
        await db.SaveChangesAsync(ct);
    }

    public async Task RevokeAllAsync(Guid userId, CancellationToken ct)
    {
        var active = await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null).ToListAsync(ct);
        foreach (var t in active) t.RevokedAt = DateTime.UtcNow;
    }

    private Task<User?> FindAsync(string email, CancellationToken ct)
    {
        var e = Normalize(email);
        return db.Users.FirstOrDefaultAsync(u => u.Email == e, ct);
    }

    private async Task<AuthOutcome> IssueAsync(User user, CancellationToken ct, RefreshToken? replacing = null)
    {
        var (access, expires) = tokens.CreateAccessToken(user);
        var raw = tokens.GenerateRefreshToken();
        var hash = tokens.HashToken(raw);
        db.RefreshTokens.Add(new RefreshToken { UserId = user.Id, TokenHash = hash, ExpiresAt = DateTime.UtcNow.AddDays(tokens.RefreshTokenDays), CreatedByIp = current.IpAddress });
        if (replacing != null)
        {
            replacing.RevokedAt = DateTime.UtcNow;
            replacing.ReplacedByTokenHash = hash;
        }
        else
        {
            user.LastLoginAt = DateTime.UtcNow;
        }
        // Housekeeping: drop long-expired tokens for this user
        var stale = await db.RefreshTokens.Where(t => t.UserId == user.Id && t.ExpiresAt < DateTime.UtcNow.AddDays(-30)).ToListAsync(ct);
        db.RefreshTokens.RemoveRange(stale);
        await db.SaveChangesAsync(ct);
        return new AuthOutcome(new AuthResponse(access, expires, user.ToDto()), raw);
    }
}

public class AccountService(IAppDbContext db, IPasswordHasher hasher, OtpService otp, AuthService auth, AuditService audit)
{
    public async Task<User> GetAsync(Guid userId, CancellationToken ct) =>
        await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct) ?? throw new NotFoundException("User not found.");

    public async Task<UserDto> UpdateProfileAsync(Guid userId, UpdateProfileRequest r, CancellationToken ct)
    {
        var u = await GetAsync(userId, ct);
        u.FullName = r.FullName.Trim();
        u.Phone = r.Phone?.Trim();
        u.Address = r.Address?.Trim();
        u.BusinessName = r.BusinessName?.Trim();
        u.PanNumber = r.PanNumber?.Trim();
        await db.SaveChangesAsync(ct);
        return u.ToDto();
    }

    public async Task RequestSensitiveOtpAsync(Guid userId, CancellationToken ct)
    {
        var u = await GetAsync(userId, ct);
        await otp.IssueAsync(u, OtpPurpose.SensitiveChange, ct);
    }

    public async Task ChangePasswordAsync(Guid userId, ChangePasswordRequest r, CancellationToken ct)
    {
        var u = await GetAsync(userId, ct);
        if (u.PasswordHash != null && (string.IsNullOrEmpty(r.CurrentPassword) || !hasher.Verify(r.CurrentPassword, u.PasswordHash)))
            throw new AppException("Current password is incorrect.");
        await otp.VerifyAsync(u, OtpPurpose.SensitiveChange, r.Code, ct);
        u.PasswordHash = hasher.Hash(r.NewPassword);
        await auth.RevokeAllAsync(u.Id, ct);
        audit.Record("PasswordChanged", "User", u.Id.ToString());
        await db.SaveChangesAsync(ct);
    }

    public async Task<UserDto> ChangeEmailAsync(Guid userId, ChangeEmailRequest r, CancellationToken ct)
    {
        var u = await GetAsync(userId, ct);
        var email = AuthService.Normalize(r.NewEmail);
        if (await db.Users.AnyAsync(x => x.Email == email && x.Id != userId, ct)) throw new ConflictException("That email is already in use.");
        await otp.VerifyAsync(u, OtpPurpose.SensitiveChange, r.Code, ct);
        audit.Record("EmailChanged", "User", u.Id.ToString(), new { old = u.Email, @new = email });
        u.Email = email;
        await db.SaveChangesAsync(ct);
        return u.ToDto();
    }

    public async Task<UserDto> SetAvatarAsync(Guid userId, string url, CancellationToken ct)
    {
        var u = await GetAsync(userId, ct);
        u.AvatarUrl = url;
        await db.SaveChangesAsync(ct);
        return u.ToDto();
    }
}
