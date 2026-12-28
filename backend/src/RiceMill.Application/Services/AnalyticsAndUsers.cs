using Microsoft.EntityFrameworkCore;
using RiceMill.Application.Common;
using RiceMill.Domain;

namespace RiceMill.Application.Services;

public class AnalyticsService(IAppDbContext db, LedgerService ledger)
{
    public async Task<AnalyticsDto> GetAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var today = now.Date;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var last30 = today.AddDays(-29);
        var last12Months = monthStart.AddMonths(-11);

        var validOrders = db.Orders.AsNoTracking().Where(o => o.Status != OrderStatus.Cancelled && o.DebitPosted);
        var salesToday = await validOrders.Where(o => o.CreatedAt >= today).SumAsync(o => (decimal?)o.Total, ct) ?? 0;
        var salesMonth = await validOrders.Where(o => o.CreatedAt >= monthStart).SumAsync(o => (decimal?)o.Total, ct) ?? 0;
        var ordersToday = await db.Orders.AsNoTracking().CountAsync(o => o.Status != OrderStatus.Cancelled && o.CreatedAt >= today, ct);
        var pendingOrders = await db.Orders.AsNoTracking().CountAsync(o => o.Status == OrderStatus.Pending || o.Status == OrderStatus.Confirmed || o.Status == OrderStatus.Processing, ct);

        var dispatched = db.Orders.AsNoTracking().Where(o => o.Status == OrderStatus.Dispatched || o.Status == OrderStatus.Delivered);
        var kgMonth = await dispatched.Where(o => (o.Dispatch != null ? o.Dispatch.DispatchedAt : o.UpdatedAt) >= monthStart).SumAsync(o => (decimal?)o.TotalWeightKg, ct) ?? 0;
        var kgTotal = await dispatched.SumAsync(o => (decimal?)o.TotalWeightKg, ct) ?? 0;

        var completedPayments = db.Payments.AsNoTracking().Where(p => p.Status == PaymentTxnStatus.Completed);
        var cash = await completedPayments.Where(p => p.Method == PaymentMethod.Cash).SumAsync(p => (decimal?)p.Amount, ct) ?? 0;
        var esewa = await completedPayments.Where(p => p.Method == PaymentMethod.Esewa).SumAsync(p => (decimal?)p.Amount, ct) ?? 0;
        var bankCheque = await completedPayments.Where(p => p.Method == PaymentMethod.Bank || p.Method == PaymentMethod.Cheque).SumAsync(p => (decimal?)p.Amount, ct) ?? 0;
        var pendingCredit = await db.Users.AsNoTracking().Where(u => u.Role == UserRole.Buyer && u.LedgerBalance > 0).SumAsync(u => (decimal?)u.LedgerBalance, ct) ?? 0;

        var overdueClients = await db.Orders.AsNoTracking()
            .Where(o => o.DebitPosted && o.Status != OrderStatus.Cancelled && o.PaidAmount < o.Total && o.DueDate < now)
            .Select(o => o.UserId).Distinct().CountAsync(ct);

        var recentOrders = await validOrders.Where(o => o.CreatedAt >= last30)
            .Select(o => new { Date = o.CreatedAt.Date, o.Total }).ToListAsync(ct);
        var dailySales = Enumerable.Range(0, 30).Select(i =>
        {
            var d = last30.AddDays(i);
            return new ChartPoint(d.ToString("MMM dd"), recentOrders.Where(x => x.Date == d).Sum(x => x.Total));
        }).ToList();

        var yearOrders = await validOrders.Where(o => o.CreatedAt >= last12Months)
            .Select(o => new { o.CreatedAt.Year, o.CreatedAt.Month, o.Total }).ToListAsync(ct);
        var monthlySales = Enumerable.Range(0, 12).Select(i =>
        {
            var d = last12Months.AddMonths(i);
            return new ChartPoint(d.ToString("MMM yy"), yearOrders.Where(x => x.Year == d.Year && x.Month == d.Month).Sum(x => x.Total));
        }).ToList();

        var byStatusRaw = await db.Orders.AsNoTracking().GroupBy(o => o.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() }).ToListAsync(ct);
        var ordersByStatus = Enum.GetValues<OrderStatus>()
            .Select(s => new ChartPoint(s.ToString(), byStatusRaw.FirstOrDefault(x => x.Status == s)?.Count ?? 0)).ToList();

        var salesByProductRaw = await db.OrderItems.AsNoTracking()
            .Join(validOrders, i => i.OrderId, o => o.Id, (i, o) => i)
            .GroupBy(i => i.ProductName)
            .Select(g => new { Name = g.Key, Total = g.Sum(x => x.LineTotal) })
            .OrderByDescending(x => x.Total).Take(8).ToListAsync(ct);
        var salesByProduct = salesByProductRaw.Select(x => new ChartPoint(x.Name, x.Total)).ToList();

        var lowStock = await db.Products.AsNoTracking().Include(p => p.Packs).Include(p => p.Tiers)
            .Where(p => p.IsActive && p.StockKg <= p.LowStockThresholdKg)
            .OrderBy(p => p.StockKg).Take(10).ToListAsync(ct);

        var topBuyerIds = await db.Users.AsNoTracking().Where(u => u.Role == UserRole.Buyer)
            .OrderByDescending(u => u.LedgerBalance).ThenBy(u => u.FullName).Take(5).Select(u => u.Id).ToListAsync(ct);
        var topBuyers = new List<LedgerSummaryDto>();
        foreach (var id in topBuyerIds) topBuyers.Add(await ledger.SummaryAsync(id, ct));

        return new AnalyticsDto(salesToday, salesMonth, ordersToday, pendingOrders, kgMonth, kgTotal, cash, esewa, bankCheque,
            pendingCredit, overdueClients, dailySales, monthlySales, ordersByStatus, salesByProduct,
            lowStock.Select(p => p.ToDto()).ToList(), topBuyers);
    }
}

public class UserAdminService(IAppDbContext db, AuditService audit, AuthService auth, ICurrentUser current)
{
    public async Task<PagedResult<UserDto>> ListAsync(string? search, UserRole? role, int page, int pageSize, CancellationToken ct)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);
        var q = db.Users.AsNoTracking().AsQueryable();
        if (role.HasValue) q = q.Where(u => u.Role == role);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = $"%{search.Trim()}%";
            q = q.Where(u => EF.Functions.ILike(u.FullName, s) || EF.Functions.ILike(u.Email, s) || EF.Functions.ILike(u.Phone ?? "", s) || EF.Functions.ILike(u.BusinessName ?? "", s));
        }
        var total = await q.CountAsync(ct);
        var list = await q.OrderByDescending(u => u.CreatedAt).Skip((Math.Max(1, page) - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new PagedResult<UserDto>(list.Select(u => u.ToDto()).ToList(), total, page, pageSize);
    }

    public async Task<UserDto> SetBlockedAsync(Guid id, bool blocked, CancellationToken ct)
    {
        if (id == current.UserId) throw new AppException("You cannot block your own account.");
        var u = await db.Users.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("User not found.");
        u.IsBlocked = blocked;
        if (blocked) await auth.RevokeAllAsync(u.Id, ct);
        audit.Record(blocked ? "UserBlocked" : "UserUnblocked", "User", u.Id.ToString(), new { u.Email });
        await db.SaveChangesAsync(ct);
        return u.ToDto();
    }

    public async Task<UserDto> SetRoleAsync(Guid id, SetRoleRequest r, CancellationToken ct)
    {
        if (id == current.UserId && r.Role != UserRole.Admin) throw new AppException("You cannot remove your own Admin role.");
        var u = await db.Users.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("User not found.");
        var before = new { u.Role, u.RequireAdminOtp };
        u.Role = r.Role;
        if (r.RequireAdminOtp.HasValue) u.RequireAdminOtp = r.RequireAdminOtp.Value;
        audit.Record("UserRoleChanged", "User", u.Id.ToString(), new { u.Email, before, after = new { u.Role, u.RequireAdminOtp } });
        await db.SaveChangesAsync(ct);
        return u.ToDto();
    }
}
