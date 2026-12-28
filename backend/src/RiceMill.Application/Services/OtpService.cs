using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RiceMill.Application.Common;
using RiceMill.Domain;

namespace RiceMill.Application.Services;

public class OtpService(IAppDbContext db, IBackgroundJobs jobs, IOptions<OtpOptions> options, IOptions<JwtOptions> jwt)
{
    private readonly OtpOptions _o = options.Value;

    private string Hash(Guid userId, OtpPurpose purpose, string code)
    {
        var pepper = string.IsNullOrEmpty(_o.Pepper) ? jwt.Value.Key : _o.Pepper;
        using var h = new HMACSHA256(Encoding.UTF8.GetBytes(pepper));
        return Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes($"{userId}:{(int)purpose}:{code}")));
    }

    public async Task IssueAsync(User user, OtpPurpose purpose, CancellationToken ct = default, string? sendTo = null)
    {
        var now = DateTime.UtcNow;
        var recent = await db.OtpCodes.Where(o => o.UserId == user.Id && o.Purpose == purpose && o.CreatedAt > now.AddHours(-1))
            .OrderByDescending(o => o.CreatedAt).ToListAsync(ct);
        var last = recent.FirstOrDefault();
        if (last != null && last.CreatedAt > now.AddSeconds(-_o.ResendCooldownSeconds))
        {
            var wait = (int)Math.Ceiling((last.CreatedAt.AddSeconds(_o.ResendCooldownSeconds) - now).TotalSeconds);
            throw new TooManyRequestsException($"Please wait {wait}s before requesting another code.");
        }
        if (recent.Count >= _o.MaxSendsPerHour)
            throw new TooManyRequestsException("Too many codes requested. Please try again later.");

        foreach (var old in recent.Where(o => o.ConsumedAt == null)) old.ConsumedAt = now; // invalidate older codes

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        db.OtpCodes.Add(new OtpCode { UserId = user.Id, Purpose = purpose, CodeHash = Hash(user.Id, purpose, code), ExpiresAt = now.AddMinutes(_o.ExpiryMinutes) });
        await db.SaveChangesAsync(ct);
        jobs.SendOtpEmail(sendTo ?? user.Email, user.FullName, code, purpose, _o.ExpiryMinutes);
    }

    public async Task VerifyAsync(User user, OtpPurpose purpose, string code, CancellationToken ct = default)
    {
        code = (code ?? "").Trim();
        var otp = await db.OtpCodes.Where(o => o.UserId == user.Id && o.Purpose == purpose && o.ConsumedAt == null)
            .OrderByDescending(o => o.CreatedAt).FirstOrDefaultAsync(ct);
        if (otp == null || otp.ExpiresAt < DateTime.UtcNow)
            throw new AppException("The code has expired or was not found. Please request a new code.");
        if (otp.Attempts >= _o.MaxAttempts)
            throw new TooManyRequestsException("Too many incorrect attempts. Please request a new code.");

        otp.Attempts++;
        var ok = code.Length == 6 && CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(Hash(user.Id, purpose, code)), Encoding.ASCII.GetBytes(otp.CodeHash));
        if (!ok)
        {
            if (otp.Attempts >= _o.MaxAttempts) otp.ConsumedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            var left = Math.Max(0, _o.MaxAttempts - otp.Attempts);
            throw new AppException(left > 0 ? $"Incorrect code. {left} attempt(s) left." : "Too many incorrect attempts. Please request a new code.");
        }
        otp.ConsumedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }
}
