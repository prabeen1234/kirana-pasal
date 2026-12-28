using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RiceMill.Application.Common;
using RiceMill.Domain;

namespace RiceMill.Application.Services;

public class OrderService(IAppDbContext db, SettingsService settings, LedgerService ledger, AuditService audit, ICurrentUser current,
    IRealtimeNotifier notifier, IBackgroundJobs jobs, IOptions<AppOptions> app)
{
    private record Priced(List<OrderItem> Items, decimal Subtotal, decimal Discount, decimal Kg, bool HasWholesalePack, Dictionary<Guid, decimal> KgByProduct, Dictionary<Guid, string> ProductNames);

    private async Task<Priced> PriceAsync(List<CartLine> rawLines, CancellationToken ct)
    {
        if (rawLines == null || rawLines.Count == 0) throw new AppException("Your cart is empty.");
        var lines = rawLines.GroupBy(i => i.PackSizeId).Select(g => new CartLine(g.Key, g.Sum(x => x.Quantity))).ToList();
        var ids = lines.Select(l => l.PackSizeId).ToList();
        var packs = await db.PackSizes.AsNoTracking().Include(p => p.Product).ThenInclude(p => p!.Tiers).Where(p => ids.Contains(p.Id)).ToListAsync(ct);
        var items = new List<OrderItem>();
        var kgByProduct = new Dictionary<Guid, decimal>();
        var names = new Dictionary<Guid, string>();
        foreach (var line in lines)
        {
            var pack = packs.FirstOrDefault(p => p.Id == line.PackSizeId) ?? throw new AppException("One of the selected pack sizes no longer exists.");
            var product = pack.Product!;
            if (!pack.IsActive || !product.IsActive) throw new AppException($"{product.Name} {pack.Label} is not available right now.");
            if (line.Quantity < pack.MinOrderQty) throw new AppException($"Minimum order for {product.Name} {pack.Label} is {pack.MinOrderQty}.");
            if (line.Quantity > 10000) throw new AppException("Quantity too large.");
            var lp = PricingCalculator.PriceLine(pack, line.Quantity, product.Tiers);
            items.Add(new OrderItem
            {
                ProductId = product.Id, PackSizeId = pack.Id, ProductName = product.Name, PackLabel = pack.Label, WeightKg = pack.WeightKg,
                Quantity = line.Quantity, UnitListPrice = lp.UnitListPrice, DiscountPercent = lp.DiscountPercent, UnitPrice = lp.UnitPrice, LineTotal = lp.LineTotal
            });
            kgByProduct[product.Id] = kgByProduct.GetValueOrDefault(product.Id) + lp.TotalKg;
            names[product.Id] = product.Name;
        }
        var subtotal = items.Sum(i => i.UnitListPrice * i.Quantity);
        var discount = items.Sum(i => (i.UnitListPrice - i.UnitPrice) * i.Quantity);
        return new Priced(items, subtotal, discount, items.Sum(i => i.WeightKg * i.Quantity), packs.Any(p => p.IsWholesale), kgByProduct, names);
    }

    private async Task<(decimal delivery, decimal tax, decimal total, bool bulk)> TotalsAsync(Priced p, DeliveryMode mode, CancellationToken ct)
    {
        var s = await settings.GetAllAsync(ct);
        decimal D(string k) => decimal.TryParse(s.GetValueOrDefault(k), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;
        var delivery = PricingCalculator.DeliveryCharge(mode, p.Kg, D("DeliveryChargeFlat"), D("FreeDeliveryAboveKg"));
        var taxable = p.Subtotal - p.Discount + delivery;
        var tax = Math.Round(taxable * D("VatPercent") / 100m, 2, MidpointRounding.AwayFromZero);
        var bulkKg = D("BulkThresholdKg");
        return (delivery, tax, taxable + tax, p.HasWholesalePack || (bulkKg > 0 && p.Kg >= bulkKg));
    }

    public async Task<QuoteDto> QuoteAsync(PriceQuoteRequest r, CancellationToken ct)
    {
        var p = await PriceAsync(r.Items, ct);
        var t = await TotalsAsync(p, r.DeliveryMode, ct);
        return new QuoteDto(p.Subtotal, p.Discount, t.delivery, t.tax, t.total, p.Kg, t.bulk, p.Items.Select(i => i.ToDto()).ToList());
    }

    public async Task<OrderDto> CreateAsync(Guid userId, CreateOrderRequest r, CancellationToken ct)
    {
        var priced = await PriceAsync(r.Items, ct);
        var totals = await TotalsAsync(priced, r.DeliveryMode, ct);
        if (r.DeliveryMode != DeliveryMode.Pickup && string.IsNullOrWhiteSpace(r.DeliveryAddress))
            throw new AppException("Delivery address is required for delivery orders.");

        var order = new Order
        {
            OrderNumber = $"RM{DateTime.UtcNow:yyMMdd}-{RandomNumberGenerator.GetInt32(100000, 999999)}",
            UserId = userId, PaymentMode = r.PaymentMode, DeliveryMode = r.DeliveryMode, Subtotal = priced.Subtotal, DiscountTotal = priced.Discount,
            DeliveryCharge = totals.delivery, TaxAmount = totals.tax, Total = totals.total, TotalWeightKg = priced.Kg, IsBulk = totals.bulk,
            DeliveryAddress = r.DeliveryAddress?.Trim(), ContactName = r.ContactName.Trim(), ContactPhone = r.ContactPhone.Trim(), Notes = r.Notes?.Trim(),
            Items = priced.Items
        };
        foreach (var i in order.Items) i.OrderId = order.Id;

        List<Product> products;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            // Lock order: user row first, then product rows (sorted) -> consistent ordering prevents deadlocks.
            var user = await db.LockUserAsync(userId, ct);
            if (user.IsBlocked) throw new ForbiddenException("Your account is blocked.");
            if (!user.EmailVerified) throw new ForbiddenException("Please verify your email before ordering.");

            products = await db.LockProductsAsync(priced.KgByProduct.Keys, ct);
            foreach (var (productId, kg) in priced.KgByProduct)
            {
                var prod = products.FirstOrDefault(p => p.Id == productId) ?? throw new AppException("Product not found.");
                if (prod.StockKg < kg)
                    throw new ConflictException($"Insufficient stock for {prod.Name}: only {prod.StockKg:0.##} kg available, {kg:0.##} kg requested.");
                prod.StockKg -= kg;
                prod.UpdatedAt = DateTime.UtcNow;
                db.StockMovements.Add(new StockMovement { ProductId = prod.Id, ChangeKg = -kg, BalanceAfterKg = prod.StockKg, Reason = $"Sold - order {order.OrderNumber}", OrderId = order.Id, UserId = userId });
            }

            switch (r.PaymentMode)
            {
                case PaymentMode.Credit:
                    if (!user.CreditApproved)
                        throw new ForbiddenException("Credit (Udharo) is available for approved buyers only. Please choose eSewa or Cash on Delivery, or contact the mill for credit approval.");
                    var advance = Math.Round(r.AdvanceAmount ?? 0, 2);
                    if (advance < 0 || advance >= order.Total) throw new AppException("Advance must be between 0 and less than the order total.");
                    var projected = user.LedgerBalance + order.Total - advance;
                    if (projected > user.CreditLimit)
                        throw new AppException($"This order exceeds your credit limit. Available credit: {Mapping.Money(Math.Max(0, user.CreditLimit - user.LedgerBalance))}. Pay a larger advance or clear dues first.");
                    order.AdvanceAmount = advance;
                    order.DueDate = DateTime.UtcNow.Date.AddDays(user.CreditDays);
                    break;
                case PaymentMode.CashOnDelivery:
                case PaymentMode.Esewa:
                    break;
            }

            if (r.PaymentMode != PaymentMode.Esewa)
            {
                var existingAdvance = Math.Max(0, -user.LedgerBalance);
                ledger.Post(user, LedgerEntryType.Debit, order.Total, $"Order {order.OrderNumber} ({order.TotalWeightKg:0.##} kg)", order.Id);
                order.DebitPosted = true;
                if (existingAdvance > 0)
                {
                    order.PaidAmount = Math.Min(existingAdvance, order.Total);
                    LedgerService.RefreshPaymentStatus(order);
                }
            }

            db.Orders.Add(order);
            audit.Record("OrderPlaced", "Order", order.Id.ToString(), new { order.OrderNumber, order.Total, order.PaymentMode, order.TotalWeightKg });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        foreach (var p in products) await notifier.StockUpdatedAsync(p.Id, p.StockKg);
        if (order.PaymentMode == PaymentMode.Esewa)
            jobs.ScheduleEsewaOrderExpiry(order.Id, TimeSpan.FromMinutes(app.Value.EsewaOrderExpiryMinutes));
        else
            jobs.SendOrderPlacedEmail(order.Id);

        var dto = await GetAsync(order.Id, null, ct);
        await notifier.OrderUpdatedAsync(userId, dto);
        if (order.DebitPosted) await notifier.LedgerUpdatedAsync(userId, await ledger.SummaryAsync(userId, ct));
        return dto;
    }

    public async Task<Order> LoadAsync(Guid id, CancellationToken ct) =>
        await db.Orders.Include(o => o.User).Include(o => o.Items).Include(o => o.Dispatch).AsSplitQuery().FirstOrDefaultAsync(o => o.Id == id, ct)
        ?? throw new NotFoundException("Order not found.");

    /// <summary>ownerId = null for staff/admin access.</summary>
    public async Task<OrderDto> GetAsync(Guid id, Guid? ownerId, CancellationToken ct)
    {
        var o = await db.Orders.AsNoTracking().Include(x => x.User).Include(x => x.Items).Include(x => x.Dispatch).AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (o == null || (ownerId != null && o.UserId != ownerId)) throw new NotFoundException("Order not found.");
        var docs = await db.Files.AsNoTracking().Where(f => f.OrderId == id).OrderBy(f => f.CreatedAt).ToListAsync(ct);
        return o.ToDto(docs);
    }

    public async Task<List<OrderDto>> MineAsync(Guid userId, string? tab, CancellationToken ct)
    {
        var q = db.Orders.AsNoTracking().Include(o => o.Items).Include(o => o.Dispatch).AsSplitQuery().Where(o => o.UserId == userId);
        q = tab?.ToLowerInvariant() switch
        {
            "active" => q.Where(o => o.Status != OrderStatus.Delivered && o.Status != OrderStatus.Cancelled),
            "delivered" => q.Where(o => o.Status == OrderStatus.Delivered),
            "cancelled" => q.Where(o => o.Status == OrderStatus.Cancelled),
            "due" => q.Where(o => o.DebitPosted && o.Status != OrderStatus.Cancelled && o.PaidAmount < o.Total),
            _ => q
        };
        var list = await q.OrderByDescending(o => o.CreatedAt).Take(200).ToListAsync(ct);
        return list.Select(o => o.ToDto()).ToList();
    }

    public async Task<PagedResult<OrderDto>> QueryAsync(OrderQuery f, CancellationToken ct)
    {
        var q = db.Orders.AsNoTracking().Include(o => o.User).Include(o => o.Items).Include(o => o.Dispatch).AsSplitQuery().AsQueryable();
        if (f.Status.HasValue) q = q.Where(o => o.Status == f.Status);
        if (f.PaymentMode.HasValue) q = q.Where(o => o.PaymentMode == f.PaymentMode);
        if (f.PaymentStatus.HasValue) q = q.Where(o => o.PaymentStatus == f.PaymentStatus);
        if (f.From.HasValue) q = q.Where(o => o.CreatedAt >= f.From.Value.ToUniversalTime());
        if (f.To.HasValue) q = q.Where(o => o.CreatedAt < f.To.Value.ToUniversalTime().AddDays(1));
        if (!string.IsNullOrWhiteSpace(f.Search))
        {
            var s = $"%{f.Search.Trim()}%";
            q = q.Where(o => EF.Functions.ILike(o.OrderNumber, s) || EF.Functions.ILike(o.ContactName, s) || EF.Functions.ILike(o.ContactPhone, s)
                             || EF.Functions.ILike(o.User!.Email, s) || EF.Functions.ILike(o.User!.FullName, s) || EF.Functions.ILike(o.Dispatch!.VehicleNumber ?? "", s));
        }
        var pageSize = Math.Clamp(f.PageSize, 1, 100);
        var total = await q.CountAsync(ct);
        var list = await q.OrderByDescending(o => o.CreatedAt).Skip((Math.Max(1, f.Page) - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new PagedResult<OrderDto>(list.Select(o => o.ToDto()).ToList(), total, f.Page, pageSize);
    }

    public async Task<OrderDto> CancelAsync(Guid id, string? reason, bool byStaff, CancellationToken ct, bool system = false)
    {
        Guid userId;
        List<Product> products;
        var ownerId = await db.Orders.Where(o => o.Id == id).Select(o => (Guid?)o.UserId).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Order not found.");
        if (!byStaff && !system && ownerId != current.UserId) throw new NotFoundException("Order not found.");
        userId = ownerId;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            // Lock ordering everywhere: user -> order -> products
            var user = await db.LockUserAsync(ownerId, ct);
            var order = await db.LockOrderAsync(id, ct) ?? throw new NotFoundException("Order not found.");
            if (order.Status == OrderStatus.Cancelled) { await tx.RollbackAsync(ct); return await GetAsync(id, null, ct); }
            if (order.Status == OrderStatus.Delivered) throw new AppException("Delivered orders cannot be cancelled.");
            if (!byStaff && !system && order.Status is not (OrderStatus.Pending or OrderStatus.Confirmed))
                throw new AppException("This order is already being packed or dispatched. Please call the mill to cancel.");

            var items = await db.OrderItems.Where(i => i.OrderId == id).ToListAsync(ct);
            order.Status = OrderStatus.Cancelled; // set before re-allocation so it is skipped
            var kgByProduct = items.GroupBy(i => i.ProductId).ToDictionary(g => g.Key, g => g.Sum(i => i.WeightKg * i.Quantity));
            products = await db.LockProductsAsync(kgByProduct.Keys, ct);
            foreach (var p in products)
            {
                p.StockKg += kgByProduct[p.Id];
                p.UpdatedAt = DateTime.UtcNow;
                db.StockMovements.Add(new StockMovement { ProductId = p.Id, ChangeKg = kgByProduct[p.Id], BalanceAfterKg = p.StockKg, Reason = $"Restocked - order {order.OrderNumber} cancelled", OrderId = order.Id, UserId = current.UserId });
            }
            if (order.DebitPosted)
            {
                ledger.Post(user, LedgerEntryType.Credit, order.Total, $"Order {order.OrderNumber} cancelled (reversal)", order.Id);
                if (order.PaidAmount > 0) await ledger.AllocateAsync(user.Id, order.PaidAmount, null, ct); // move paid amount to other open orders
            }
            order.Status = OrderStatus.Cancelled;
            order.CancelledAt = DateTime.UtcNow;
            order.CancelReason = string.IsNullOrWhiteSpace(reason) ? (system ? "Payment not completed in time" : "Cancelled") : reason.Trim();
            order.UpdatedAt = DateTime.UtcNow;
            audit.Record("OrderCancelled", "Order", order.Id.ToString(), new { order.OrderNumber, order.CancelReason, by = system ? "system" : byStaff ? "staff" : "buyer" });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        foreach (var p in products) await notifier.StockUpdatedAsync(p.Id, p.StockKg);
        jobs.SendOrderCancelledEmail(id);
        var dto = await GetAsync(id, null, ct);
        await notifier.OrderUpdatedAsync(userId, dto);
        await notifier.LedgerUpdatedAsync(userId, await ledger.SummaryAsync(userId, ct));
        return dto;
    }

    private static readonly Dictionary<OrderStatus, OrderStatus[]> Transitions = new()
    {
        [OrderStatus.Pending] = new[] { OrderStatus.Confirmed, OrderStatus.Processing },
        [OrderStatus.Confirmed] = new[] { OrderStatus.Processing, OrderStatus.Dispatched },
        [OrderStatus.Processing] = new[] { OrderStatus.Dispatched },
        [OrderStatus.Dispatched] = new[] { OrderStatus.Delivered },
    };

    public async Task<OrderDto> UpdateStatusAsync(Guid id, UpdateOrderStatusRequest r, CancellationToken ct)
    {
        if (r.Status == OrderStatus.Cancelled) return await CancelAsync(id, r.Note, true, ct);
        var o = await LoadAsync(id, ct);
        if (!Transitions.TryGetValue(o.Status, out var allowed) || !allowed.Contains(r.Status))
            throw new AppException($"Cannot change status from {o.Status} to {r.Status}.");
        if (o.PaymentMode == PaymentMode.Esewa && o.PaymentStatus != PaymentStatus.Paid)
            throw new AppException("This order is awaiting eSewa payment.");
        if (r.Status == OrderStatus.Dispatched && o.Dispatch == null)
        {
            if (o.DeliveryMode != DeliveryMode.Pickup) throw new AppException("Assign vehicle/driver details using the dispatch form first.");
            o.Dispatch = new Dispatch { OrderId = o.Id, DeliveryMode = DeliveryMode.Pickup, AssignedById = current.UserId, Notes = "Customer pickup" };
            db.Dispatches.Add(o.Dispatch);
        }
        var old = o.Status;
        o.Status = r.Status;
        o.UpdatedAt = DateTime.UtcNow;
        if (r.Status is OrderStatus.Confirmed or OrderStatus.Processing && o.ConfirmedAt == null)
        {
            o.ConfirmedAt = DateTime.UtcNow;
            jobs.SendOrderConfirmationEmail(o.Id);
        }
        if (r.Status == OrderStatus.Delivered) o.DeliveredAt = DateTime.UtcNow;
        audit.Record("OrderStatusChanged", "Order", o.Id.ToString(), new { o.OrderNumber, from = old, to = r.Status, r.Note });
        await db.SaveChangesAsync(ct);
        if (r.Status == OrderStatus.Dispatched) jobs.SendDispatchEmail(o.Id);
        var dto = await GetAsync(id, null, ct);
        await notifier.OrderUpdatedAsync(o.UserId, dto);
        return dto;
    }

    public async Task<OrderDto> AssignDispatchAsync(Guid id, DispatchRequest r, CancellationToken ct)
    {
        var o = await LoadAsync(id, ct);
        if (o.Status is OrderStatus.Cancelled or OrderStatus.Delivered) throw new AppException($"Order is {o.Status}.");
        if (o.PaymentMode == PaymentMode.Esewa && o.PaymentStatus != PaymentStatus.Paid) throw new AppException("This order is awaiting eSewa payment.");
        var isNew = o.Dispatch == null;
        var d = o.Dispatch ?? new Dispatch { OrderId = o.Id };
        var before = isNew ? null : new { d.VehicleNumber, d.DriverName, d.DriverPhone };
        d.DeliveryMode = r.DeliveryMode;
        d.VehicleNumber = r.VehicleNumber?.Trim();
        d.VehicleType = r.VehicleType?.Trim();
        d.DriverName = r.DriverName?.Trim();
        d.DriverPhone = r.DriverPhone?.Trim();
        d.DispatchedAt = r.DispatchedAt?.ToUniversalTime() ?? DateTime.UtcNow;
        d.EstimatedArrival = r.EstimatedArrival?.ToUniversalTime();
        d.TransportCompany = r.TransportCompany?.Trim();
        d.GatePassNumber = string.IsNullOrWhiteSpace(r.GatePassNumber) ? $"GP-{o.OrderNumber[2..]}" : r.GatePassNumber.Trim();
        d.WeighbridgeSlipRef = r.WeighbridgeSlipRef?.Trim();
        d.Notes = r.Notes?.Trim();
        d.AssignedById = current.UserId;
        if (isNew) { o.Dispatch = d; db.Dispatches.Add(d); }
        var old = o.Status;
        if (o.Status is OrderStatus.Pending or OrderStatus.Confirmed or OrderStatus.Processing)
        {
            o.Status = OrderStatus.Dispatched;
            o.ConfirmedAt ??= DateTime.UtcNow;
        }
        o.UpdatedAt = DateTime.UtcNow;
        audit.Record(isNew ? "DispatchAssigned" : "DispatchUpdated", "Order", o.Id.ToString(), new { o.OrderNumber, before, after = new { d.VehicleNumber, d.DriverName, d.DriverPhone, d.GatePassNumber }, statusFrom = old });
        await db.SaveChangesAsync(ct);
        jobs.SendDispatchEmail(o.Id);
        var dto = await GetAsync(id, null, ct);
        await notifier.OrderUpdatedAsync(o.UserId, dto);
        return dto;
    }
}
