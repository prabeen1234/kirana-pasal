using RiceMill.Domain;

namespace RiceMill.Application.Common;

// ---------- Auth ----------
public record RegisterRequest(string FullName, string Email, string? Phone, string Password);
public record VerifyOtpRequest(string Email, string Code);
public record ResendOtpRequest(string Email, OtpPurpose Purpose);
public record LoginRequest(string Email, string Password);
public record GoogleLoginRequest(string IdToken);
public record ForgotPasswordRequest(string Email);
public record ResetPasswordRequest(string Email, string Code, string NewPassword);
public record UserDto(Guid Id, string Email, string FullName, string? Phone, string? Address, string? BusinessName, string? PanNumber,
    string? AvatarUrl, string Role, bool EmailVerified, bool CreditApproved, decimal CreditLimit, int CreditDays, decimal LedgerBalance,
    bool HasPassword, bool RequireAdminOtp, bool IsBlocked, DateTime CreatedAt, DateTime? LastLoginAt);
public record AuthResponse(string? AccessToken, DateTime? ExpiresAt, UserDto? User, bool RequiresOtp = false, bool RequiresEmailVerification = false, string? Message = null);
public record AuthOutcome(AuthResponse Response, string? RefreshToken);

// ---------- Account ----------
public record UpdateProfileRequest(string FullName, string? Phone, string? Address, string? BusinessName, string? PanNumber);
public record ChangePasswordRequest(string? CurrentPassword, string NewPassword, string Code);
public record ChangeEmailRequest(string NewEmail, string Code);

// ---------- Catalog ----------
public record PackSizeDto(Guid Id, decimal WeightKg, string Label, decimal Price, decimal PricePerKg, bool IsWholesale, int MinOrderQty, bool IsActive, int SortOrder, bool InStock, int MaxQuantity);
public record PriceTierDto(Guid Id, string Label, int? MinQuantity, decimal? MinTotalKg, decimal DiscountPercent, bool IsActive);
public record ProductDto(Guid Id, string Name, string Slug, string? NepaliName, string? Description, string? Category, string? ImageUrl,
    decimal StockKg, decimal LowStockThresholdKg, bool IsActive, bool LowStock, List<PackSizeDto> Packs, List<PriceTierDto> Tiers);
public record PackSizeUpsert(Guid? Id, decimal WeightKg, string? Label, decimal Price, bool IsWholesale, int MinOrderQty, bool IsActive, int SortOrder);
public record PriceTierUpsert(Guid? Id, string Label, int? MinQuantity, decimal? MinTotalKg, decimal DiscountPercent, bool IsActive);
public record ProductUpsertRequest(string Name, string? NepaliName, string? Description, string? Category, decimal LowStockThresholdKg, bool IsActive,
    decimal? InitialStockKg, List<PackSizeUpsert> Packs, List<PriceTierUpsert> Tiers);
public record RestockRequest(decimal ChangeKg, string Reason);
public record StockMovementDto(Guid Id, decimal ChangeKg, decimal BalanceAfterKg, string Reason, Guid? OrderId, DateTime CreatedAt);
public record PriceQuoteRequest(List<CartLine> Items, DeliveryMode DeliveryMode);

// ---------- Orders ----------
public record CartLine(Guid PackSizeId, int Quantity);
public record CreateOrderRequest(List<CartLine> Items, PaymentMode PaymentMode, DeliveryMode DeliveryMode, string ContactName, string ContactPhone,
    string? DeliveryAddress, string? Notes, decimal? AdvanceAmount);
public record OrderItemDto(Guid Id, Guid ProductId, Guid PackSizeId, string ProductName, string PackLabel, decimal WeightKg, int Quantity, decimal UnitListPrice, decimal DiscountPercent, decimal UnitPrice, decimal LineTotal);
public record DispatchDto(DeliveryMode DeliveryMode, string? VehicleNumber, string? VehicleType, string? DriverName, string? DriverPhone, DateTime DispatchedAt,
    DateTime? EstimatedArrival, string? TransportCompany, string? GatePassNumber, string? WeighbridgeSlipRef, string? Notes);
public record FileDto(Guid Id, string OriginalName, string ContentType, long SizeBytes, string Category, string Url, string? Note, DateTime CreatedAt);
public record OrderDto(Guid Id, string OrderNumber, Guid UserId, string? CustomerName, string? CustomerEmail, string Status, string PaymentMode, string PaymentStatus,
    string DeliveryMode, decimal Subtotal, decimal DiscountTotal, decimal DeliveryCharge, decimal TaxAmount, decimal Total, decimal PaidAmount, decimal Balance,
    decimal AdvanceAmount, decimal TotalWeightKg, bool IsBulk, DateTime? DueDate, string? DeliveryAddress, string ContactName, string ContactPhone, string? Notes,
    DateTime CreatedAt, DateTime? ConfirmedAt, DateTime? DeliveredAt, DateTime? CancelledAt, string? CancelReason,
    List<OrderItemDto> Items, DispatchDto? Dispatch, List<FileDto> Documents);
public record QuoteDto(decimal Subtotal, decimal DiscountTotal, decimal DeliveryCharge, decimal TaxAmount, decimal Total, decimal TotalWeightKg, bool IsBulk, List<OrderItemDto> Items);
public record UpdateOrderStatusRequest(OrderStatus Status, string? Note);
public record CancelOrderRequest(string? Reason);
public record DispatchRequest(DeliveryMode DeliveryMode, string? VehicleNumber, string? VehicleType, string? DriverName, string? DriverPhone,
    DateTime? DispatchedAt, DateTime? EstimatedArrival, string? TransportCompany, string? GatePassNumber, string? WeighbridgeSlipRef, string? Notes);
public record CollectCashRequest(decimal? Amount, string? Note);
public record OrderQuery(string? Search, OrderStatus? Status, PaymentMode? PaymentMode, PaymentStatus? PaymentStatus, DateTime? From, DateTime? To, int Page = 1, int PageSize = 20);
public record PagedResult<T>(List<T> Items, int Total, int Page, int PageSize);

// ---------- Payments & ledger ----------
public record InitiateEsewaRequest(Guid? OrderId, decimal? Amount);
public record EsewaVerifyRequest(string Data);
public record EsewaFailureRequest(string? TransactionUuid);
public record PaymentDto(Guid Id, Guid UserId, string? CustomerName, Guid? OrderId, string? OrderNumber, string Method, string Status, decimal Amount,
    string? TransactionUuid, string? EsewaRefId, string? Reference, string? Note, string? ReceiptNumber, Guid? ReceiptFileId, DateTime CreatedAt, DateTime? CompletedAt);
public record PaymentResultDto(string Status, string Message, PaymentDto? Payment, Guid? OrderId);
public record ManualPaymentRequest(Guid UserId, Guid? OrderId, PaymentMethod Method, decimal Amount, string? Reference, string? Note, Guid? ReceiptFileId);
public record LedgerAdjustmentRequest(Guid UserId, LedgerEntryType Type, decimal Amount, string Note);
public record CreditSettingsRequest(bool CreditApproved, decimal CreditLimit, int CreditDays);
public record LedgerEntryDto(Guid Id, string Type, decimal Amount, decimal BalanceAfter, string Description, Guid? OrderId, string? OrderNumber, Guid? PaymentId, DateTime CreatedAt);
public record LedgerSummaryDto(Guid UserId, string CustomerName, string Email, string? Phone, decimal TotalPurchased, decimal TotalPaid, decimal Balance, decimal CreditLimit,
    decimal AvailableCredit, bool CreditApproved, int CreditDays, decimal OverdueAmount, DateTime? NextDueDate, int OpenOrders);

// ---------- Admin ----------
public record AuditLogDto(Guid Id, Guid? ActorId, string? ActorEmail, string Action, string EntityType, string? EntityId, string? Details, string? IpAddress, DateTime CreatedAt);
public record SetBlockedRequest(bool Blocked);
public record SetRoleRequest(UserRole Role, bool? RequireAdminOtp);
public record ChartPoint(string Label, decimal Value);
public record AnalyticsDto(decimal SalesToday, decimal SalesThisMonth, int OrdersToday, int PendingOrders, decimal KgDispatchedThisMonth, decimal KgDispatchedTotal,
    decimal CashCollected, decimal EsewaCollected, decimal BankChequeCollected, decimal PendingCredit, int OverdueClients,
    List<ChartPoint> DailySales, List<ChartPoint> MonthlySales, List<ChartPoint> OrdersByStatus, List<ChartPoint> SalesByProduct,
    List<ProductDto> LowStock, List<LedgerSummaryDto> TopBuyers);
public record SettingsDto(Dictionary<string, string> Values);
