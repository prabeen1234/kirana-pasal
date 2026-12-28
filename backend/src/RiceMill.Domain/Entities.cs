namespace RiceMill.Domain;

public abstract class Entity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class User : Entity
{
    public string Email { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? BusinessName { get; set; }
    public string? PanNumber { get; set; }
    public string? PasswordHash { get; set; }
    public string? GoogleSubject { get; set; }
    public string? AvatarUrl { get; set; }
    public UserRole Role { get; set; } = UserRole.Buyer;
    public bool EmailVerified { get; set; }
    public bool IsBlocked { get; set; }
    public bool RequireAdminOtp { get; set; }
    public bool CreditApproved { get; set; }
    public decimal CreditLimit { get; set; }
    public int CreditDays { get; set; } = 30;
    /// <summary>Running khata balance. Positive = buyer owes the mill.</summary>
    public decimal LedgerBalance { get; set; }
    public DateTime? LastLoginAt { get; set; }
}

public class OtpCode : Entity
{
    public Guid UserId { get; set; }
    public OtpPurpose Purpose { get; set; }
    public string CodeHash { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
    public int Attempts { get; set; }
    public DateTime? ConsumedAt { get; set; }
}

public class RefreshToken : Entity
{
    public Guid UserId { get; set; }
    public User? User { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? ReplacedByTokenHash { get; set; }
    public string? CreatedByIp { get; set; }
}

public class Product : Entity
{
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public string? NepaliName { get; set; }
    public string? Description { get; set; }
    public string? Category { get; set; }
    public string? ImageUrl { get; set; }
    public decimal StockKg { get; set; }
    public decimal LowStockThresholdKg { get; set; } = 200;
    public bool IsActive { get; set; } = true;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public List<PackSize> Packs { get; set; } = new();
    public List<PriceTier> Tiers { get; set; } = new();
}

public class PackSize : Entity
{
    public Guid ProductId { get; set; }
    public Product? Product { get; set; }
    public decimal WeightKg { get; set; }
    public string Label { get; set; } = "";
    public decimal Price { get; set; }
    public bool IsWholesale { get; set; }
    public int MinOrderQty { get; set; } = 1;
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
}

public class PriceTier : Entity
{
    public Guid ProductId { get; set; }
    public string Label { get; set; } = "";
    public int? MinQuantity { get; set; }
    public decimal? MinTotalKg { get; set; }
    public decimal DiscountPercent { get; set; }
    public bool IsActive { get; set; } = true;
}

public class StockMovement : Entity
{
    public Guid ProductId { get; set; }
    public decimal ChangeKg { get; set; }
    public decimal BalanceAfterKg { get; set; }
    public string Reason { get; set; } = "";
    public Guid? OrderId { get; set; }
    public Guid? UserId { get; set; }
}

public class Order : Entity
{
    public string OrderNumber { get; set; } = "";
    public Guid UserId { get; set; }
    public User? User { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Pending;
    public PaymentMode PaymentMode { get; set; }
    public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.Unpaid;
    public DeliveryMode DeliveryMode { get; set; }
    public decimal Subtotal { get; set; }
    public decimal DiscountTotal { get; set; }
    public decimal DeliveryCharge { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal Total { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal AdvanceAmount { get; set; }
    public decimal TotalWeightKg { get; set; }
    public bool IsBulk { get; set; }
    public DateTime? DueDate { get; set; }
    public string? DeliveryAddress { get; set; }
    public string ContactName { get; set; } = "";
    public string ContactPhone { get; set; } = "";
    public string? Notes { get; set; }
    public bool DebitPosted { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? CancelReason { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public List<OrderItem> Items { get; set; } = new();
    public Dispatch? Dispatch { get; set; }
    public decimal Balance => Math.Max(0, Total - PaidAmount);
}

public class OrderItem : Entity
{
    public Guid OrderId { get; set; }
    public Guid ProductId { get; set; }
    public Guid PackSizeId { get; set; }
    public string ProductName { get; set; } = "";
    public string PackLabel { get; set; } = "";
    public decimal WeightKg { get; set; }
    public int Quantity { get; set; }
    public decimal UnitListPrice { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
}

public class Dispatch : Entity
{
    public Guid OrderId { get; set; }
    public DeliveryMode DeliveryMode { get; set; }
    public string? VehicleNumber { get; set; }
    public string? VehicleType { get; set; }
    public string? DriverName { get; set; }
    public string? DriverPhone { get; set; }
    public DateTime DispatchedAt { get; set; } = DateTime.UtcNow;
    public DateTime? EstimatedArrival { get; set; }
    public string? TransportCompany { get; set; }
    public string? GatePassNumber { get; set; }
    public string? WeighbridgeSlipRef { get; set; }
    public string? Notes { get; set; }
    public Guid? AssignedById { get; set; }
}

public class Payment : Entity
{
    public Guid UserId { get; set; }
    public User? User { get; set; }
    public Guid? OrderId { get; set; }
    public PaymentMethod Method { get; set; }
    public PaymentTxnStatus Status { get; set; } = PaymentTxnStatus.Pending;
    public decimal Amount { get; set; }
    public string? TransactionUuid { get; set; }
    /// <summary>Exact total_amount string signed and sent to eSewa.</summary>
    public string? TotalAmountString { get; set; }
    public string? EsewaRefId { get; set; }
    public string? Reference { get; set; }
    public string? Note { get; set; }
    public Guid? ReceiptFileId { get; set; }
    public Guid? RecordedById { get; set; }
    public string? ReceiptNumber { get; set; }
    public string? GatewayResponse { get; set; }
    public DateTime? CompletedAt { get; set; }
}

public class LedgerEntry : Entity
{
    public Guid UserId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? PaymentId { get; set; }
    public LedgerEntryType Type { get; set; }
    public decimal Amount { get; set; }
    public decimal BalanceAfter { get; set; }
    public string Description { get; set; } = "";
    public Guid? CreatedById { get; set; }
}

public class AuditLog : Entity
{
    public Guid? ActorId { get; set; }
    public string? ActorEmail { get; set; }
    public string Action { get; set; } = "";
    public string EntityType { get; set; } = "";
    public string? EntityId { get; set; }
    public string? Details { get; set; }
    public string? IpAddress { get; set; }
}

public class StoredFile : Entity
{
    public Guid? OwnerId { get; set; }
    public FileCategory Category { get; set; }
    public string OriginalName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
    public string StorageKey { get; set; } = "";
    public bool IsPublic { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? PaymentId { get; set; }
    public string? Note { get; set; }
}

public class SiteSetting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}
