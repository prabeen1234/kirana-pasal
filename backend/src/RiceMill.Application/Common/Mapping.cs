using RiceMill.Domain;

namespace RiceMill.Application.Common;

public static class Mapping
{
    public static UserDto ToDto(this User u) => new(u.Id, u.Email, u.FullName, u.Phone, u.Address, u.BusinessName, u.PanNumber, u.AvatarUrl,
        u.Role.ToString(), u.EmailVerified, u.CreditApproved, u.CreditLimit, u.CreditDays, u.LedgerBalance, u.PasswordHash != null,
        u.RequireAdminOtp, u.IsBlocked, u.CreatedAt, u.LastLoginAt);

    public static ProductDto ToDto(this Product p) => new(p.Id, p.Name, p.Slug, p.NepaliName, p.Description, p.Category, p.ImageUrl,
        p.StockKg, p.LowStockThresholdKg, p.IsActive, p.StockKg <= p.LowStockThresholdKg,
        p.Packs.OrderBy(x => x.SortOrder).ThenBy(x => x.WeightKg).Select(k => new PackSizeDto(k.Id, k.WeightKg, k.Label, k.Price,
            k.WeightKg > 0 ? Math.Round(k.Price / k.WeightKg, 2) : 0, k.IsWholesale, k.MinOrderQty, k.IsActive, k.SortOrder,
            p.StockKg >= k.WeightKg * k.MinOrderQty, k.WeightKg > 0 ? (int)Math.Floor(p.StockKg / k.WeightKg) : 0)).ToList(),
        p.Tiers.OrderBy(t => t.MinQuantity ?? 0).ThenBy(t => t.MinTotalKg ?? 0)
            .Select(t => new PriceTierDto(t.Id, t.Label, t.MinQuantity, t.MinTotalKg, t.DiscountPercent, t.IsActive)).ToList());

    public static OrderItemDto ToDto(this OrderItem i) => new(i.Id, i.ProductId, i.PackSizeId, i.ProductName, i.PackLabel, i.WeightKg, i.Quantity,
        i.UnitListPrice, i.DiscountPercent, i.UnitPrice, i.LineTotal);

    public static DispatchDto? ToDto(this Dispatch? d) => d == null ? null : new(d.DeliveryMode, d.VehicleNumber, d.VehicleType, d.DriverName, d.DriverPhone,
        d.DispatchedAt, d.EstimatedArrival, d.TransportCompany, d.GatePassNumber, d.WeighbridgeSlipRef, d.Notes);

    public static FileDto ToDto(this StoredFile f) => new(f.Id, f.OriginalName, f.ContentType, f.SizeBytes, f.Category.ToString(),
        f.IsPublic ? $"/api/files/public/{f.Id}" : $"/api/files/{f.Id}", f.Note, f.CreatedAt);

    public static OrderDto ToDto(this Order o, IEnumerable<StoredFile>? docs = null) => new(o.Id, o.OrderNumber, o.UserId, o.User?.FullName, o.User?.Email,
        o.Status.ToString(), o.PaymentMode.ToString(), o.PaymentStatus.ToString(), o.DeliveryMode.ToString(), o.Subtotal, o.DiscountTotal, o.DeliveryCharge,
        o.TaxAmount, o.Total, o.PaidAmount, o.Balance, o.AdvanceAmount, o.TotalWeightKg, o.IsBulk, o.DueDate, o.DeliveryAddress, o.ContactName, o.ContactPhone,
        o.Notes, o.CreatedAt, o.ConfirmedAt, o.DeliveredAt, o.CancelledAt, o.CancelReason, o.Items.Select(i => i.ToDto()).ToList(), o.Dispatch.ToDto(),
        (docs ?? Enumerable.Empty<StoredFile>()).Select(d => d.ToDto()).ToList());

    public static PaymentDto ToDto(this Payment p, string? orderNumber = null) => new(p.Id, p.UserId, p.User?.FullName, p.OrderId, orderNumber,
        p.Method.ToString(), p.Status.ToString(), p.Amount, p.TransactionUuid, p.EsewaRefId, p.Reference, p.Note, p.ReceiptNumber, p.ReceiptFileId,
        p.CreatedAt, p.CompletedAt);

    public static AuditLogDto ToDto(this AuditLog a) => new(a.Id, a.ActorId, a.ActorEmail, a.Action, a.EntityType, a.EntityId, a.Details, a.IpAddress, a.CreatedAt);

    public static string Money(decimal v) => "Rs. " + v.ToString("N2", System.Globalization.CultureInfo.InvariantCulture);
}
