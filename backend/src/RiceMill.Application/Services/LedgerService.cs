using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using RiceMill.Application.Common;
using RiceMill.Domain;

namespace RiceMill.Application.Services;

public class LedgerService(IAppDbContext db, ICurrentUser current, AuditService audit, IRealtimeNotifier notifier)
{
    /// <summary>Posts a khata entry. Caller MUST hold the user row lock inside a transaction.</summary>
    public LedgerEntry Post(User lockedUser, LedgerEntryType type, decimal amount, string description, Guid? orderId = null, Guid? paymentId = null)
    {
        if (amount <= 0) throw new AppException("Ledger amount must be positive.");
        lockedUser.LedgerBalance += type == LedgerEntryType.Debit ? amount : -amount;
        var e = new LedgerEntry
        {
            UserId = lockedUser.Id, Type = type, Amount = amount, BalanceAfter = lockedUser.LedgerBalance, Description = description,
            OrderId = orderId, PaymentId = paymentId, CreatedById = current.UserId
        };
        db.LedgerEntries.Add(e);
        return e;
    }

    public static void RefreshPaymentStatus(Order o) =>
        o.PaymentStatus = o.PaidAmount >= o.Total && o.Total > 0 ? PaymentStatus.Paid : o.PaidAmount > 0 ? PaymentStatus.Partial : PaymentStatus.Unpaid;

    /// <summary>Allocates a credit amount to the preferred order first, then to the oldest open orders (FIFO).</summary>
    public async Task<List<Order>> AllocateAsync(Guid userId, decimal amount, Order? preferred, CancellationToken ct)
    {
        var touched = new List<Order>();
        var remaining = amount;
        void Apply(Order o)
        {
            if (remaining <= 0 || o.Status == OrderStatus.Cancelled) return;
            var take = Math.Min(remaining, o.Total - o.PaidAmount);
            if (take <= 0) return;
            o.PaidAmount += take;
            o.UpdatedAt = DateTime.UtcNow;
            remaining -= take;
            RefreshPaymentStatus(o);
            touched.Add(o);
        }
        if (preferred != null) Apply(preferred);
        if (remaining > 0)
        {
            var open = await db.Orders.Where(o => o.UserId == userId && o.DebitPosted && o.Status != OrderStatus.Cancelled && o.PaidAmount < o.Total)
                .OrderBy(o => o.DueDate ?? o.CreatedAt).ThenBy(o => o.CreatedAt).ToListAsync(ct);
            foreach (var o in open.Where(o => preferred == null || o.Id != preferred.Id))
            {
                if (remaining <= 0) break;
                Apply(o);
            }
        }
        return touched;
    }

    public async Task<LedgerSummaryDto> SummaryAsync(Guid userId, CancellationToken ct)
    {
        var u = await db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == userId, ct) ?? throw new NotFoundException("User not found.");
        var entries = db.LedgerEntries.AsNoTracking().Where(e => e.UserId == userId);
        var debits = await entries.Where(e => e.Type == LedgerEntryType.Debit).SumAsync(e => (decimal?)e.Amount, ct) ?? 0;
        var reversals = await entries.Where(e => e.Type == LedgerEntryType.Credit && e.PaymentId == null && e.OrderId != null).SumAsync(e => (decimal?)e.Amount, ct) ?? 0;
        var paid = await entries.Where(e => e.Type == LedgerEntryType.Credit && (e.PaymentId != null || e.OrderId == null)).SumAsync(e => (decimal?)e.Amount, ct) ?? 0;
        var now = DateTime.UtcNow;
        var open = await db.Orders.AsNoTracking().Where(o => o.UserId == userId && o.DebitPosted && o.Status != OrderStatus.Cancelled && o.PaidAmount < o.Total)
            .Select(o => new { o.Total, o.PaidAmount, o.DueDate }).ToListAsync(ct);
        var overdue = open.Where(o => o.DueDate < now).Sum(o => o.Total - o.PaidAmount);
        var next = open.Where(o => o.DueDate >= now).Select(o => o.DueDate).Min();
        return new LedgerSummaryDto(u.Id, u.FullName, u.Email, u.Phone, debits - reversals, paid, u.LedgerBalance, u.CreditLimit,
            u.CreditApproved ? Math.Max(0, u.CreditLimit - u.LedgerBalance) : 0, u.CreditApproved, u.CreditDays, Math.Min(overdue, Math.Max(0, u.LedgerBalance)), next, open.Count);
    }

    public async Task<PagedResult<LedgerEntryDto>> EntriesAsync(Guid userId, int page, int pageSize, CancellationToken ct)
    {
        pageSize = Math.Clamp(pageSize, 1, 500);
        var q = db.LedgerEntries.AsNoTracking().Where(e => e.UserId == userId);
        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.BalanceAfter).Skip((Math.Max(1, page) - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var orderIds = rows.Where(r => r.OrderId != null).Select(r => r.OrderId!.Value).Distinct().ToList();
        var numbers = await db.Orders.Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.OrderNumber, ct);
        return new PagedResult<LedgerEntryDto>(rows.Select(e => new LedgerEntryDto(e.Id, e.Type.ToString(), e.Amount, e.BalanceAfter, e.Description, e.OrderId,
            e.OrderId != null ? numbers.GetValueOrDefault(e.OrderId.Value) : null, e.PaymentId, e.CreatedAt)).ToList(), total, page, pageSize);
    }

    public async Task<List<LedgerEntry>> AllEntriesAsync(Guid userId, CancellationToken ct) =>
        await db.LedgerEntries.AsNoTracking().Where(e => e.UserId == userId).OrderBy(e => e.CreatedAt).ToListAsync(ct);

    public async Task<string> StatementCsvAsync(Guid userId, CancellationToken ct)
    {
        var u = await db.Users.AsNoTracking().FirstAsync(x => x.Id == userId, ct);
        var rows = await AllEntriesAsync(userId, ct);
        var sb = new StringBuilder();
        sb.AppendLine($"Statement for,{Csv(u.FullName)},{Csv(u.Email)}");
        sb.AppendLine("Date,Description,Debit,Credit,Balance");
        foreach (var e in rows)
            sb.AppendLine(string.Join(',', e.CreatedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), Csv(e.Description),
                e.Type == LedgerEntryType.Debit ? e.Amount.ToString("0.00", CultureInfo.InvariantCulture) : "",
                e.Type == LedgerEntryType.Credit ? e.Amount.ToString("0.00", CultureInfo.InvariantCulture) : "",
                e.BalanceAfter.ToString("0.00", CultureInfo.InvariantCulture)));
        return sb.ToString();
    }

    private static string Csv(string? v)
    {
        v ??= "";
        if (v.Length > 0 && "=+-@".Contains(v[0])) v = "'" + v; // CSV injection guard
        return v.Contains(',') || v.Contains('"') || v.Contains('\n') ? $"\"{v.Replace("\"", "\"\"")}\"" : v;
    }

    public async Task<PagedResult<LedgerSummaryDto>> ClientsAsync(string? search, bool onlyDue, int page, int pageSize, CancellationToken ct)
    {
        pageSize = Math.Clamp(pageSize, 1, 200);
        var q = db.Users.AsNoTracking().Where(u => u.Role == UserRole.Buyer);
        if (onlyDue) q = q.Where(u => u.LedgerBalance > 0);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = $"%{search.Trim()}%";
            q = q.Where(u => EF.Functions.ILike(u.FullName, s) || EF.Functions.ILike(u.Email, s) || EF.Functions.ILike(u.Phone ?? "", s) || EF.Functions.ILike(u.BusinessName ?? "", s));
        }
        var total = await q.CountAsync(ct);
        var ids = await q.OrderByDescending(u => u.LedgerBalance).ThenBy(u => u.FullName).Skip((Math.Max(1, page) - 1) * pageSize).Take(pageSize).Select(u => u.Id).ToListAsync(ct);
        var list = new List<LedgerSummaryDto>();
        foreach (var id in ids) list.Add(await SummaryAsync(id, ct));
        return new PagedResult<LedgerSummaryDto>(list, total, page, pageSize);
    }

    public async Task<LedgerSummaryDto> UpdateCreditAsync(Guid userId, CreditSettingsRequest r, CancellationToken ct)
    {
        var u = await db.Users.FirstOrDefaultAsync(x => x.Id == userId, ct) ?? throw new NotFoundException("User not found.");
        audit.Record("CreditSettingsChanged", "User", u.Id.ToString(), new
        {
            before = new { u.CreditApproved, u.CreditLimit, u.CreditDays },
            after = new { r.CreditApproved, r.CreditLimit, r.CreditDays }
        });
        u.CreditApproved = r.CreditApproved;
        u.CreditLimit = r.CreditLimit;
        u.CreditDays = r.CreditDays;
        await db.SaveChangesAsync(ct);
        var s = await SummaryAsync(userId, ct);
        await notifier.LedgerUpdatedAsync(userId, s);
        return s;
    }

    public async Task<LedgerSummaryDto> AdjustAsync(LedgerAdjustmentRequest r, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var u = await db.LockUserAsync(r.UserId, ct);
        var desc = (r.Type == LedgerEntryType.Debit ? "Adjustment (debit): " : "Adjustment (credit): ") + r.Note.Trim();
        Post(u, r.Type, r.Amount, desc);
        if (r.Type == LedgerEntryType.Credit) await AllocateAsync(u.Id, r.Amount, null, ct);
        audit.Record("LedgerAdjusted", "User", u.Id.ToString(), new { r.Type, r.Amount, r.Note, balance = u.LedgerBalance });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        var s = await SummaryAsync(u.Id, ct);
        await notifier.LedgerUpdatedAsync(u.Id, s);
        return s;
    }
}

public class FileService(IAppDbContext db, IFileStorage storage, ICurrentUser current)
{
    public const long MaxBytes = 5 * 1024 * 1024;
    private static readonly Dictionary<string, (string Ext, byte[][] Magic)> Allowed = new()
    {
        ["image/jpeg"] = (".jpg", new[] { new byte[] { 0xFF, 0xD8, 0xFF } }),
        ["image/png"] = (".png", new[] { new byte[] { 0x89, 0x50, 0x4E, 0x47 } }),
        ["image/webp"] = (".webp", new[] { "RIFF"u8.ToArray() }),
        ["application/pdf"] = (".pdf", new[] { "%PDF"u8.ToArray() }),
    };

    public async Task<StoredFile> UploadAsync(Stream input, string fileName, string contentType, long length, FileCategory category,
        Guid? orderId = null, Guid? paymentId = null, string? note = null, CancellationToken ct = default)
    {
        if (length <= 0) throw new AppException("File is empty.");
        if (length > MaxBytes) throw new AppException("File is too large (max 5 MB).");
        contentType = (contentType ?? "").ToLowerInvariant();
        if (!Allowed.TryGetValue(contentType, out var spec)) throw new AppException("Only JPG, PNG, WEBP images or PDF documents are allowed.");
        var imageOnly = category is FileCategory.Logo or FileCategory.ProductImage or FileCategory.Avatar;
        if (imageOnly && contentType == "application/pdf") throw new AppException("Please upload an image file.");

        using var ms = new MemoryStream();
        await input.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();
        if (!spec.Magic.Any(m => bytes.Length >= m.Length && bytes.AsSpan(0, m.Length).SequenceEqual(m)))
            throw new AppException("File content does not match its type.");

        ms.Position = 0;
        var key = await storage.SaveAsync(ms, spec.Ext, ct);
        var safeName = Path.GetFileName(fileName ?? "file");
        if (safeName.Length > 150) safeName = safeName[^150..];
        var f = new StoredFile
        {
            OwnerId = current.UserId, Category = category, OriginalName = safeName, ContentType = contentType, SizeBytes = bytes.Length,
            StorageKey = key, IsPublic = imageOnly, OrderId = orderId, PaymentId = paymentId, Note = note
        };
        db.Files.Add(f);
        await db.SaveChangesAsync(ct);
        return f;
    }

    public async Task<(StoredFile File, Stream Content)> OpenAsync(Guid id, bool publicOnly, CancellationToken ct)
    {
        var f = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("File not found.");
        if (publicOnly && !f.IsPublic) throw new NotFoundException("File not found.");
        if (!f.IsPublic)
        {
            var uid = current.UserId ?? throw new UnauthorizedException("Sign in required.");
            var allowed = current.IsAdmin || f.OwnerId == uid;
            if (!allowed && f.OrderId != null) allowed = await db.Orders.AnyAsync(o => o.Id == f.OrderId && o.UserId == uid, ct);
            if (!allowed && f.PaymentId != null) allowed = await db.Payments.AnyAsync(p => p.Id == f.PaymentId && p.UserId == uid, ct);
            if (!allowed) throw new ForbiddenException("You cannot access this file.");
        }
        var stream = await storage.OpenReadAsync(f.StorageKey, ct) ?? throw new NotFoundException("File content missing.");
        return (f, stream);
    }
}
