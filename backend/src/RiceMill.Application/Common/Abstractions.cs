using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using RiceMill.Domain;

namespace RiceMill.Application.Common;

public class AppException(string message, int statusCode = 400) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
public class NotFoundException(string message) : AppException(message, 404);
public class ConflictException(string message) : AppException(message, 409);
public class ForbiddenException(string message) : AppException(message, 403);
public class UnauthorizedException(string message) : AppException(message, 401);
public class TooManyRequestsException(string message) : AppException(message, 429);

public interface IAppDbContext
{
    DbSet<User> Users { get; }
    DbSet<OtpCode> OtpCodes { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<Product> Products { get; }
    DbSet<PackSize> PackSizes { get; }
    DbSet<PriceTier> PriceTiers { get; }
    DbSet<StockMovement> StockMovements { get; }
    DbSet<Order> Orders { get; }
    DbSet<OrderItem> OrderItems { get; }
    DbSet<Dispatch> Dispatches { get; }
    DbSet<Payment> Payments { get; }
    DbSet<LedgerEntry> LedgerEntries { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<StoredFile> Files { get; }
    DbSet<SiteSetting> Settings { get; }
    DatabaseFacade Database { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);

    /// <summary>SELECT ... FOR UPDATE on the user row (serialises ledger/credit operations).</summary>
    Task<User> LockUserAsync(Guid userId, CancellationToken ct = default);
    /// <summary>SELECT ... FOR UPDATE on products (ordered by id to avoid deadlocks).</summary>
    Task<List<Product>> LockProductsAsync(IEnumerable<Guid> productIds, CancellationToken ct = default);
    Task<Payment?> LockPaymentByUuidAsync(string transactionUuid, CancellationToken ct = default);
    Task<Order?> LockOrderAsync(Guid orderId, CancellationToken ct = default);
}

public interface ICurrentUser
{
    Guid? UserId { get; }
    string? Email { get; }
    bool IsAdmin { get; }
    string? IpAddress { get; }
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hash);
}

public interface ITokenService
{
    (string Token, DateTime ExpiresAt) CreateAccessToken(User user);
    string GenerateRefreshToken();
    string HashToken(string raw);
    int RefreshTokenDays { get; }
}

public record GoogleUserInfo(string Subject, string Email, string Name, string? Picture, bool EmailVerified);
public interface IGoogleTokenValidator
{
    Task<GoogleUserInfo> ValidateAsync(string idToken, CancellationToken ct = default);
}

public record EmailAttachment(string FileName, byte[] Content, string ContentType = "application/pdf");
public record EmailMessage(string To, string ToName, string Subject, string HtmlBody, IReadOnlyList<EmailAttachment>? Attachments = null);
public interface IEmailService
{
    Task SendAsync(EmailMessage message, CancellationToken ct = default);
}

public interface IPdfService
{
    byte[] Invoice(Order order, User buyer, BusinessInfo biz);
    byte[] DeliveryChallan(Order order, User buyer, BusinessInfo biz);
    byte[] GatePass(Order order, User buyer, BusinessInfo biz);
    byte[] PaymentReceipt(Payment payment, User buyer, Order? order, BusinessInfo biz);
    byte[] LedgerStatement(User buyer, IReadOnlyList<LedgerEntry> entries, LedgerSummaryDto summary, BusinessInfo biz);
}

public record EsewaFormData(string FormUrl, Dictionary<string, string> Fields);
public record EsewaStatusResult(string Status, decimal? TotalAmount, string? RefId, string Raw);
public record EsewaCallback(string TransactionCode, string Status, string TotalAmount, string TransactionUuid, string ProductCode, string SignedFieldNames, string Signature, Dictionary<string, string> AllFields);
public interface IEsewaGateway
{
    EsewaFormData BuildForm(Payment payment);
    string Sign(string message);
    EsewaCallback DecodeCallback(string base64Data);
    bool VerifyCallbackSignature(EsewaCallback callback);
    Task<EsewaStatusResult> CheckStatusAsync(string transactionUuid, string totalAmount, CancellationToken ct = default);
}

public interface IFileStorage
{
    Task<string> SaveAsync(Stream content, string extension, CancellationToken ct = default);
    Task<Stream?> OpenReadAsync(string storageKey, CancellationToken ct = default);
}

public interface IRealtimeNotifier
{
    Task OrderUpdatedAsync(Guid userId, OrderDto order);
    Task LedgerUpdatedAsync(Guid userId, LedgerSummaryDto summary);
    Task StockUpdatedAsync(Guid productId, decimal stockKg);
}

public interface IBackgroundJobs
{
    void SendOtpEmail(string email, string name, string code, OtpPurpose purpose, int minutes);
    void SendOrderPlacedEmail(Guid orderId);
    void SendOrderConfirmationEmail(Guid orderId);
    void SendDispatchEmail(Guid orderId);
    void SendPaymentReceiptEmail(Guid paymentId);
    void SendPaymentFailedEmail(Guid paymentId);
    void SendOrderCancelledEmail(Guid orderId);
    void ScheduleEsewaOrderExpiry(Guid orderId, TimeSpan delay);
}

public record BusinessInfo(string Name, string Address, string Phone, string Email, string Pan, string? LogoKey, decimal VatPercent, string FrontendUrl);
