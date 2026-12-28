using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RiceMill.Application.Common;
using RiceMill.Domain;

namespace RiceMill.Application.Services;

public class PaymentService(IAppDbContext db, IEsewaGateway esewa, LedgerService ledger, AuditService audit, ICurrentUser current,
    IRealtimeNotifier notifier, IBackgroundJobs jobs, OrderService orders, ILogger<PaymentService> log)
{
    public static string FormatAmount(decimal a) =>
        a == decimal.Truncate(a) ? decimal.Truncate(a).ToString(CultureInfo.InvariantCulture) : a.ToString("0.00", CultureInfo.InvariantCulture);

    private static string NewUuid() => $"RM-{DateTime.UtcNow:yyMMddHHmmss}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(4))}";
    private static string NewReceipt() => $"RC{DateTime.UtcNow:yyMMdd}-{RandomNumberGenerator.GetInt32(100000, 999999)}";

    public async Task<EsewaFormData> InitiateEsewaAsync(Guid userId, InitiateEsewaRequest r, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct) ?? throw new NotFoundException("User not found.");
        if (user.IsBlocked) throw new ForbiddenException("Account blocked.");
        decimal amount;
        Guid? orderId = null;
        if (r.OrderId is Guid oid)
        {
            var o = await db.Orders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == oid && x.UserId == userId, ct) ?? throw new NotFoundException("Order not found.");
            if (o.Status == OrderStatus.Cancelled) throw new AppException("This order was cancelled.");
            var remaining = o.Total - o.PaidAmount;
            if (remaining <= 0) throw new AppException("This order is already fully paid.");
            amount = o.PaymentMode == PaymentMode.Esewa && o.PaidAmount == 0 ? remaining : (r.Amount ?? remaining);
            if (amount <= 0 || amount > remaining) throw new AppException($"Amount must be between Rs. 1 and {Mapping.Money(remaining)}.");
            orderId = o.Id;
        }
        else
        {
            if (user.LedgerBalance <= 0) throw new AppException("You have no outstanding dues.");
            amount = r.Amount ?? user.LedgerBalance;
            if (amount <= 0 || amount > user.LedgerBalance) throw new AppException($"Amount must be between Rs. 1 and {Mapping.Money(user.LedgerBalance)}.");
        }
        amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (amount < 1) throw new AppException("Minimum online payment is Rs. 1.");

        var p = new Payment
        {
            UserId = userId, OrderId = orderId, Method = PaymentMethod.Esewa, Amount = amount,
            TransactionUuid = NewUuid(), TotalAmountString = FormatAmount(amount)
        };
        db.Payments.Add(p);
        audit.Record("EsewaInitiated", "Payment", p.Id.ToString(), new { p.TransactionUuid, p.Amount, orderId });
        await db.SaveChangesAsync(ct);
        return esewa.BuildForm(p);
    }

    public async Task<PaymentResultDto> VerifyCallbackAsync(string base64Data, CancellationToken ct)
    {
        EsewaCallback cb;
        try { cb = esewa.DecodeCallback(base64Data); }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Invalid eSewa callback payload");
            throw new AppException("Invalid payment response.");
        }
        if (!esewa.VerifyCallbackSignature(cb))
        {
            log.LogWarning("eSewa callback signature mismatch for {Uuid}", cb.TransactionUuid);
            throw new AppException("Payment signature verification failed.");
        }
        // Signature alone is not trusted for settlement: always confirm with eSewa's status API.
        return await ConfirmAsync(cb.TransactionUuid, ct);
    }

    public async Task<PaymentResultDto> ConfirmAsync(string uuid, CancellationToken ct, bool markFailedIfNotComplete = false)
    {
        var snapshot = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.TransactionUuid == uuid, ct) ?? throw new NotFoundException("Payment not found.");
        if (snapshot.Status == PaymentTxnStatus.Completed)
            return new PaymentResultDto("COMPLETE", "Payment already confirmed.", snapshot.ToDto(), snapshot.OrderId);
        if (snapshot.Status is PaymentTxnStatus.Failed && !markFailedIfNotComplete && snapshot.CompletedAt == null && snapshot.Note == "Amount mismatch")
            return new PaymentResultDto("FAILED", "Payment failed verification.", snapshot.ToDto(), snapshot.OrderId);

        EsewaStatusResult st;
        try { st = await esewa.CheckStatusAsync(uuid, snapshot.TotalAmountString!, ct); }
        catch (Exception ex)
        {
            log.LogError(ex, "eSewa status check failed for {Uuid}", uuid);
            return new PaymentResultDto("PENDING", "We could not reach eSewa to verify the payment. It will be re-checked automatically within a few minutes.", snapshot.ToDto(), snapshot.OrderId);
        }

        var completed = false;
        var failed = false;
        var orderConfirmed = false;
        Payment p;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            p = await db.LockPaymentByUuidAsync(uuid, ct) ?? throw new NotFoundException("Payment not found.");
            if (p.Status == PaymentTxnStatus.Completed)
            {
                await tx.RollbackAsync(ct);
                return new PaymentResultDto("COMPLETE", "Payment already confirmed.", p.ToDto(), p.OrderId);
            }
            p.GatewayResponse = st.Raw.Length > 2000 ? st.Raw[..2000] : st.Raw;
            if (st.Status == "COMPLETE")
            {
                if (st.TotalAmount != p.Amount)
                {
                    p.Status = PaymentTxnStatus.Failed;
                    p.Note = "Amount mismatch";
                    audit.Record("EsewaAmountMismatch", "Payment", p.Id.ToString(), new { expected = p.Amount, got = st.TotalAmount, uuid });
                    failed = true;
                }
                else
                {
                    p.Status = PaymentTxnStatus.Completed;
                    p.EsewaRefId = st.RefId;
                    p.CompletedAt = DateTime.UtcNow;
                    p.ReceiptNumber = NewReceipt();
                    var user = await db.LockUserAsync(p.UserId, ct);
                    orderConfirmed = await ApplyAsync(user, p, ct);
                    completed = true;
                }
            }
            else if (st.Status is "CANCELED" or "FULL_REFUND" or "PARTIAL_REFUND" ||
                     (st.Status == "NOT_FOUND" && (markFailedIfNotComplete || p.CreatedAt < DateTime.UtcNow.AddMinutes(-30))))
            {
                p.Status = st.Status == "CANCELED" || st.Status == "NOT_FOUND" ? PaymentTxnStatus.Cancelled : PaymentTxnStatus.Failed;
                failed = true;
            }
            else if (markFailedIfNotComplete && st.Status != "PENDING" && st.Status != "AMBIGUOUS")
            {
                p.Status = PaymentTxnStatus.Failed;
                failed = true;
            }
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        if (completed) await AfterPaymentAsync(p, orderConfirmed, ct);
        if (failed) jobs.SendPaymentFailedEmail(p.Id);
        return completed
            ? new PaymentResultDto("COMPLETE", "Payment successful. Thank you!", p.ToDto(), p.OrderId)
            : failed
                ? new PaymentResultDto("FAILED", "The payment was not completed.", p.ToDto(), p.OrderId)
                : new PaymentResultDto(st.Status, "Payment is still being processed by eSewa. We will update you automatically.", p.ToDto(), p.OrderId);
    }

    /// <summary>Posts ledger entries and allocates the payment. Caller holds the user lock. Returns true if an eSewa order became confirmed.</summary>
    private async Task<bool> ApplyAsync(User user, Payment p, CancellationToken ct)
    {
        Order? order = p.OrderId != null ? await db.LockOrderAsync(p.OrderId.Value, ct) : null;
        if (order != null && order.Status != OrderStatus.Cancelled && !order.DebitPosted)
        {
            var existingAdvance = Math.Max(0, -user.LedgerBalance);
            ledger.Post(user, LedgerEntryType.Debit, order.Total, $"Order {order.OrderNumber} ({order.TotalWeightKg:0.##} kg)", order.Id);
            order.DebitPosted = true;
            if (existingAdvance > 0)
            {
                order.PaidAmount += Math.Min(existingAdvance, order.Total);
                LedgerService.RefreshPaymentStatus(order);
            }
        }
        var label = p.Method switch { PaymentMethod.Esewa => "eSewa", PaymentMethod.Cash => "Cash", PaymentMethod.Bank => "Bank transfer", _ => "Cheque" };
        ledger.Post(user, LedgerEntryType.Credit, p.Amount, $"{label} payment {p.ReceiptNumber}" + (order != null ? $" for {order.OrderNumber}" : "") +
                                                          (string.IsNullOrWhiteSpace(p.Reference) ? "" : $" (Ref: {p.Reference})"), p.OrderId, p.Id);
        await ledger.AllocateAsync(user.Id, p.Amount, order is { Status: not OrderStatus.Cancelled } ? order : null, ct);

        var confirmed = false;
        if (order is { PaymentMode: PaymentMode.Esewa, Status: OrderStatus.Pending, PaymentStatus: PaymentStatus.Paid })
        {
            order.Status = OrderStatus.Confirmed;
            order.ConfirmedAt = DateTime.UtcNow;
            confirmed = true;
        }
        if (order?.Status == OrderStatus.Cancelled)
            audit.Record("LatePaymentOnCancelledOrder", "Payment", p.Id.ToString(), new { order.OrderNumber, p.Amount, note = "Kept as advance credit on the buyer khata" });
        audit.Record("PaymentRecorded", "Payment", p.Id.ToString(), new { p.Method, p.Amount, p.Reference, p.EsewaRefId, order = order?.OrderNumber, balance = user.LedgerBalance });
        return confirmed;
    }

    private async Task AfterPaymentAsync(Payment p, bool orderConfirmed, CancellationToken ct)
    {
        jobs.SendPaymentReceiptEmail(p.Id);
        if (orderConfirmed && p.OrderId != null) jobs.SendOrderConfirmationEmail(p.OrderId.Value);
        await notifier.LedgerUpdatedAsync(p.UserId, await ledger.SummaryAsync(p.UserId, ct));
        if (p.OrderId != null) await notifier.OrderUpdatedAsync(p.UserId, await orders.GetAsync(p.OrderId.Value, null, ct));
    }

    public async Task<PaymentResultDto> FailureCallbackAsync(string? uuid, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(uuid)) return new PaymentResultDto("FAILED", "Payment was cancelled.", null, null);
        var exists = await db.Payments.AnyAsync(p => p.TransactionUuid == uuid, ct);
        if (!exists) return new PaymentResultDto("FAILED", "Payment was cancelled.", null, null);
        // Even on the failure URL we ask eSewa: a late success must not be lost.
        return await ConfirmAsync(uuid, ct, markFailedIfNotComplete: true);
    }

    public async Task<PaymentDto> RecordManualAsync(ManualPaymentRequest r, CancellationToken ct)
    {
        if (r.Method == PaymentMethod.Esewa) throw new AppException("eSewa payments are recorded automatically.");
        Payment p;
        bool confirmed;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            var user = await db.LockUserAsync(r.UserId, ct);
            if (r.OrderId != null)
            {
                var o = await db.Orders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == r.OrderId && x.UserId == r.UserId, ct) ?? throw new NotFoundException("Order not found for this buyer.");
                if (o.Status == OrderStatus.Cancelled) throw new AppException("Order is cancelled.");
            }
            p = new Payment
            {
                UserId = r.UserId, OrderId = r.OrderId, Method = r.Method, Status = PaymentTxnStatus.Completed, Amount = Math.Round(r.Amount, 2),
                Reference = r.Reference?.Trim(), Note = r.Note?.Trim(), ReceiptFileId = r.ReceiptFileId, RecordedById = current.UserId,
                CompletedAt = DateTime.UtcNow, ReceiptNumber = NewReceipt()
            };
            db.Payments.Add(p);
            if (r.ReceiptFileId != null)
            {
                var f = await db.Files.FirstOrDefaultAsync(x => x.Id == r.ReceiptFileId, ct) ?? throw new AppException("Receipt file not found.");
                f.PaymentId = p.Id;
                f.OrderId ??= r.OrderId;
            }
            confirmed = await ApplyAsync(user, p, ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        await AfterPaymentAsync(p, confirmed, ct);
        return p.ToDto();
    }

    public async Task<PaymentDto> CollectCashAsync(Guid orderId, CollectCashRequest r, CancellationToken ct)
    {
        var o = await db.Orders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == orderId, ct) ?? throw new NotFoundException("Order not found.");
        var amount = r.Amount ?? o.Balance;
        if (amount <= 0) throw new AppException("Nothing left to collect on this order.");
        return await RecordManualAsync(new ManualPaymentRequest(o.UserId, o.Id, PaymentMethod.Cash, amount, "Cash on delivery", r.Note, null), ct);
    }

    public async Task<int> ReconcilePendingAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var pending = await db.Payments.AsNoTracking()
            .Where(p => p.Method == PaymentMethod.Esewa && p.Status == PaymentTxnStatus.Pending && p.CreatedAt < now.AddMinutes(-2) && p.CreatedAt > now.AddDays(-3))
            .Select(p => new { p.TransactionUuid, p.CreatedAt }).Take(100).ToListAsync(ct);
        var n = 0;
        foreach (var p in pending)
        {
            try
            {
                var res = await ConfirmAsync(p.TransactionUuid!, ct, markFailedIfNotComplete: p.CreatedAt < now.AddDays(-1));
                if (res.Status == "COMPLETE") n++;
            }
            catch (Exception ex) { log.LogWarning(ex, "Reconcile failed for {Uuid}", p.TransactionUuid); }
        }
        return n;
    }

    public async Task ExpireUnpaidEsewaOrderAsync(Guid orderId, CancellationToken ct)
    {
        var o = await db.Orders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == orderId, ct);
        if (o is not { PaymentMode: PaymentMode.Esewa, Status: OrderStatus.Pending } || o.PaidAmount > 0) return;
        var uuids = await db.Payments.Where(p => p.OrderId == orderId && p.Status == PaymentTxnStatus.Pending).Select(p => p.TransactionUuid!).ToListAsync(ct);
        foreach (var u in uuids)
        {
            var res = await ConfirmAsync(u, ct);
            if (res.Status == "COMPLETE") return;
        }
        var fresh = await db.Orders.AsNoTracking().FirstAsync(x => x.Id == orderId, ct);
        if (fresh.Status == OrderStatus.Pending && fresh.PaidAmount == 0)
            await orders.CancelAsync(orderId, "eSewa payment not completed within the time limit", true, ct, system: true);
    }

    public async Task<List<PaymentDto>> MineAsync(Guid userId, CancellationToken ct)
    {
        var list = await db.Payments.AsNoTracking().Where(p => p.UserId == userId && p.Status != PaymentTxnStatus.Pending).OrderByDescending(p => p.CreatedAt).Take(200).ToListAsync(ct);
        return await WithOrderNumbers(list, ct);
    }

    public async Task<PagedResult<PaymentDto>> QueryAsync(string? search, PaymentMethod? method, PaymentTxnStatus? status, Guid? userId, int page, int pageSize, CancellationToken ct)
    {
        var q = db.Payments.AsNoTracking().Include(p => p.User).AsQueryable();
        if (method.HasValue) q = q.Where(p => p.Method == method);
        if (status.HasValue) q = q.Where(p => p.Status == status);
        if (userId.HasValue) q = q.Where(p => p.UserId == userId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = $"%{search.Trim()}%";
            q = q.Where(p => EF.Functions.ILike(p.TransactionUuid ?? "", s) || EF.Functions.ILike(p.ReceiptNumber ?? "", s) || EF.Functions.ILike(p.Reference ?? "", s)
                             || EF.Functions.ILike(p.EsewaRefId ?? "", s) || EF.Functions.ILike(p.User!.FullName, s) || EF.Functions.ILike(p.User!.Email, s));
        }
        pageSize = Math.Clamp(pageSize, 1, 100);
        var total = await q.CountAsync(ct);
        var list = await q.OrderByDescending(p => p.CreatedAt).Skip((Math.Max(1, page) - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new PagedResult<PaymentDto>(await WithOrderNumbers(list, ct), total, page, pageSize);
    }

    private async Task<List<PaymentDto>> WithOrderNumbers(List<Payment> list, CancellationToken ct)
    {
        var ids = list.Where(p => p.OrderId != null).Select(p => p.OrderId!.Value).Distinct().ToList();
        var nums = await db.Orders.Where(o => ids.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.OrderNumber, ct);
        return list.Select(p => p.ToDto(p.OrderId != null ? nums.GetValueOrDefault(p.OrderId.Value) : null)).ToList();
    }

    public async Task<Payment> GetEntityAsync(Guid id, Guid? ownerId, CancellationToken ct)
    {
        var p = await db.Payments.AsNoTracking().Include(x => x.User).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p == null || (ownerId != null && p.UserId != ownerId) || p.Status != PaymentTxnStatus.Completed) throw new NotFoundException("Receipt not found.");
        return p;
    }
}
