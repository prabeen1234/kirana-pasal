using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RiceMill.Application.Common;
using RiceMill.Application.Services;
using RiceMill.Domain;

namespace RiceMill.API.Controllers;

[ApiController, Route("api/auth"), EnableRateLimiting("auth")]
public class AuthController(AuthService auth, IWebHostEnvironment env,
    IValidator<RegisterRequest> regVal, IValidator<LoginRequest> loginVal, IValidator<ResetPasswordRequest> resetVal) : ControllerBase
{
    private const string RefreshCookie = "rm_refresh";

    private void SetRefreshCookie(string raw)
    {
        Response.Cookies.Append(RefreshCookie, raw, new CookieOptions
        {
            HttpOnly = true, Secure = !env.IsDevelopment(), SameSite = SameSiteMode.Lax,
            Expires = DateTimeOffset.UtcNow.AddDays(7), Path = "/api/auth"
        });
    }

    [HttpPost("register")]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest r, CancellationToken ct)
    {
        await regVal.ValidateAndThrowAsync(r, ct);
        return Ok(await auth.RegisterAsync(r, ct));
    }

    [HttpPost("verify-email"), EnableRateLimiting("otp")]
    public async Task<ActionResult<AuthResponse>> VerifyEmail(VerifyOtpRequest r, CancellationToken ct)
    {
        var res = await auth.VerifyEmailAsync(r, ct);
        if (res.RefreshToken != null) SetRefreshCookie(res.RefreshToken);
        return Ok(res.Response);
    }

    [HttpPost("resend-otp"), EnableRateLimiting("otp")]
    public async Task<IActionResult> ResendOtp(ResendOtpRequest r, CancellationToken ct)
    {
        await auth.ResendOtpAsync(r, ct);
        return Ok(new { message = "If the account exists, a new code has been sent." });
    }

    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest r, CancellationToken ct)
    {
        await loginVal.ValidateAndThrowAsync(r, ct);
        var res = await auth.LoginAsync(r, ct);
        if (res.RefreshToken != null) SetRefreshCookie(res.RefreshToken);
        return Ok(res.Response);
    }

    [HttpPost("verify-admin-otp"), EnableRateLimiting("otp")]
    public async Task<ActionResult<AuthResponse>> VerifyAdminOtp(VerifyOtpRequest r, CancellationToken ct)
    {
        var res = await auth.VerifyAdminOtpAsync(r, ct);
        if (res.RefreshToken != null) SetRefreshCookie(res.RefreshToken);
        return Ok(res.Response);
    }

    [HttpPost("google")]
    public async Task<ActionResult<AuthResponse>> Google(GoogleLoginRequest r, CancellationToken ct)
    {
        var res = await auth.GoogleLoginAsync(r, ct);
        if (res.RefreshToken != null) SetRefreshCookie(res.RefreshToken);
        return Ok(res.Response);
    }

    [HttpPost("refresh")]
    public async Task<ActionResult<AuthResponse>> Refresh(CancellationToken ct)
    {
        var res = await auth.RefreshAsync(Request.Cookies[RefreshCookie], ct);
        if (res.RefreshToken != null) SetRefreshCookie(res.RefreshToken);
        return Ok(res.Response);
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await auth.LogoutAsync(Request.Cookies[RefreshCookie], ct);
        Response.Cookies.Delete(RefreshCookie, new CookieOptions { Path = "/api/auth" });
        return Ok();
    }

    [HttpPost("forgot-password"), EnableRateLimiting("otp")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest r, CancellationToken ct)
    {
        await auth.ForgotPasswordAsync(r, ct);
        return Ok(new { message = "If the account exists, a reset code has been sent." });
    }

    [HttpPost("reset-password"), EnableRateLimiting("otp")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest r, CancellationToken ct)
    {
        await resetVal.ValidateAndThrowAsync(r, ct);
        await auth.ResetPasswordAsync(r, ct);
        return Ok(new { message = "Password updated. You can now sign in." });
    }
}

[ApiController, Route("api/account"), Authorize]
public class AccountController(AccountService account, FileService files, ICurrentUser current,
    IValidator<UpdateProfileRequest> profVal, IValidator<ChangePasswordRequest> pwdVal) : ControllerBase
{
    private Guid UserId => current.UserId ?? throw new UnauthorizedException("Sign in required.");

    [HttpGet("me")]
    public async Task<ActionResult<UserDto>> Me(CancellationToken ct) => Ok((await account.GetAsync(UserId, ct)).ToDto());

    [HttpPut("profile")]
    public async Task<ActionResult<UserDto>> UpdateProfile(UpdateProfileRequest r, CancellationToken ct)
    {
        await profVal.ValidateAndThrowAsync(r, ct);
        return Ok(await account.UpdateProfileAsync(UserId, r, ct));
    }

    [HttpPost("request-otp"), EnableRateLimiting("otp")]
    public async Task<IActionResult> RequestOtp(CancellationToken ct)
    {
        await account.RequestSensitiveOtpAsync(UserId, ct);
        return Ok(new { message = "A 6-digit code was sent to your email." });
    }

    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest r, CancellationToken ct)
    {
        await pwdVal.ValidateAndThrowAsync(r, ct);
        await account.ChangePasswordAsync(UserId, r, ct);
        return Ok(new { message = "Password changed. Please sign in again." });
    }

    [HttpPost("change-email")]
    public async Task<ActionResult<UserDto>> ChangeEmail(ChangeEmailRequest r, CancellationToken ct)
        => Ok(await account.ChangeEmailAsync(UserId, r, ct));

    [HttpPost("avatar")]
    public async Task<ActionResult<UserDto>> UploadAvatar(IFormFile file, CancellationToken ct)
    {
        await using var s = file.OpenReadStream();
        var stored = await files.UploadAsync(s, file.FileName, file.ContentType, file.Length, FileCategory.Avatar, ct: ct);
        return Ok(await account.SetAvatarAsync(UserId, stored.ToDto().Url, ct));
    }
}
