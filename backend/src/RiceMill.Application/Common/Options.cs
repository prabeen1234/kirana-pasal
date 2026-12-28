namespace RiceMill.Application.Common;

public class JwtOptions
{
    public string Issuer { get; set; } = "RiceMill";
    public string Audience { get; set; } = "RiceMillClients";
    public string Key { get; set; } = "";
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;
}

public class EsewaOptions
{
    public string ProductCode { get; set; } = "EPAYTEST";
    public string SecretKey { get; set; } = "";
    public string BaseUrl { get; set; } = "https://rc-epay.esewa.com.np/api/epay/main/v2/form";
    public string StatusUrl { get; set; } = "https://rc.esewa.com.np/api/epay/transaction/status/";
    public string SuccessUrl { get; set; } = "http://localhost:4200/payment/esewa/success";
    public string FailureUrl { get; set; } = "http://localhost:4200/payment/esewa/failure";
}

public class SmtpOptions
{
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public bool UseStartTls { get; set; } = true;
    public string FromEmail { get; set; } = "no-reply@ricemill.local";
    public string FromName { get; set; } = "Rice Mill";
    /// <summary>When set, emails are sent via Resend HTTPS API (works on Render Free tier where SMTP ports are blocked).</summary>
    public string? ResendApiKey { get; set; }
    /// <summary>When Host is empty, emails are written as .eml files here (dev).</summary>
    public string PickupDirectory { get; set; } = "mail-outbox";
}

public class GoogleOptions
{
    public string ClientId { get; set; } = "";
}

public class OtpOptions
{
    public int ExpiryMinutes { get; set; } = 10;
    public int ResendCooldownSeconds { get; set; } = 60;
    public int MaxAttempts { get; set; } = 5;
    public int MaxSendsPerHour { get; set; } = 6;
    public string Pepper { get; set; } = "";
}

public class AppOptions
{
    public string FrontendUrl { get; set; } = "http://localhost:4200";
    public string PublicApiUrl { get; set; } = "http://localhost:5080";
    public int EsewaOrderExpiryMinutes { get; set; } = 30;
}
