using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using RiceMill.Application.Common;
using RiceMill.Domain;

namespace RiceMill.Application.Services;

public class CatalogService(IAppDbContext db, AuditService audit, ICurrentUser current, IRealtimeNotifier notifier)
{
    private IQueryable<Product> Query() => db.Products.Include(p => p.Packs).Include(p => p.Tiers);

    public static ProductDto PublicView(ProductDto p) => p with
    {
        Packs = p.Packs.Where(k => k.IsActive).ToList(),
        Tiers = p.Tiers.Where(t => t.IsActive).ToList()
    };

    public async Task<List<ProductDto>> ListAsync(bool admin, string? search, CancellationToken ct)
    {
        var q = Query().AsNoTracking();
        if (!admin) q = q.Where(p => p.IsActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = $"%{search.Trim()}%";
            q = q.Where(p => EF.Functions.ILike(p.Name, s) || EF.Functions.ILike(p.Category ?? "", s) || EF.Functions.ILike(p.NepaliName ?? "", s));
        }
        var list = await q.OrderBy(p => p.Name).ToListAsync(ct);
        return list.Select(p => admin ? p.ToDto() : PublicView(p.ToDto())).ToList();
    }

    public async Task<ProductDto> GetAsync(string idOrSlug, bool admin, CancellationToken ct)
    {
        var q = Query().AsNoTracking();
        var p = Guid.TryParse(idOrSlug, out var id)
            ? await q.FirstOrDefaultAsync(x => x.Id == id, ct)
            : await q.FirstOrDefaultAsync(x => x.Slug == idOrSlug, ct);
        if (p == null || (!admin && !p.IsActive)) throw new NotFoundException("Product not found.");
        return admin ? p.ToDto() : PublicView(p.ToDto());
    }

    private async Task<string> UniqueSlugAsync(string name, Guid? exceptId, CancellationToken ct)
    {
        var baseSlug = Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        if (baseSlug.Length == 0) baseSlug = "rice";
        var slug = baseSlug;
        var i = 2;
        while (await db.Products.AnyAsync(p => p.Slug == slug && p.Id != exceptId, ct)) slug = $"{baseSlug}-{i++}";
        return slug;
    }

    public async Task<ProductDto> CreateAsync(ProductUpsertRequest r, CancellationToken ct)
    {
        var p = new Product
        {
            Name = r.Name.Trim(), NepaliName = r.NepaliName, Description = r.Description, Category = r.Category,
            LowStockThresholdKg = r.LowStockThresholdKg, IsActive = r.IsActive, Slug = await UniqueSlugAsync(r.Name, null, ct),
            StockKg = Math.Max(0, r.InitialStockKg ?? 0)
        };
        SyncPacks(p, r.Packs);
        SyncTiers(p, r.Tiers);
        db.Products.Add(p);
        if (p.StockKg > 0)
            db.StockMovements.Add(new StockMovement { ProductId = p.Id, ChangeKg = p.StockKg, BalanceAfterKg = p.StockKg, Reason = "Opening stock", UserId = current.UserId });
        audit.Record("ProductCreated", "Product", p.Id.ToString(), new { p.Name, p.StockKg, packs = r.Packs.Select(x => new { x.WeightKg, x.Price }) });
        await db.SaveChangesAsync(ct);
        return p.ToDto();
    }

    public async Task<ProductDto> UpdateAsync(Guid id, ProductUpsertRequest r, CancellationToken ct)
    {
        var p = await Query().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Product not found.");
        var before = new { p.Name, p.IsActive, packs = p.Packs.Select(x => new { x.Id, x.WeightKg, x.Price, x.IsActive }).ToList(), tiers = p.Tiers.Select(t => new { t.Label, t.DiscountPercent }).ToList() };
        if (p.Name != r.Name.Trim()) p.Slug = await UniqueSlugAsync(r.Name, p.Id, ct);
        p.Name = r.Name.Trim();
        p.NepaliName = r.NepaliName;
        p.Description = r.Description;
        p.Category = r.Category;
        p.LowStockThresholdKg = r.LowStockThresholdKg;
        p.IsActive = r.IsActive;
        p.UpdatedAt = DateTime.UtcNow;
        SyncPacks(p, r.Packs);
        SyncTiers(p, r.Tiers);
        audit.Record("ProductUpdated", "Product", p.Id.ToString(), new
        {
            before,
            after = new { p.Name, p.IsActive, packs = p.Packs.Select(x => new { x.Id, x.WeightKg, x.Price, x.IsActive }), tiers = p.Tiers.Select(t => new { t.Label, t.DiscountPercent }) }
        });
        await db.SaveChangesAsync(ct);
        return p.ToDto();
    }

    private void SyncPacks(Product p, List<PackSizeUpsert> packs)
    {
        var keep = new HashSet<Guid>();
        foreach (var u in packs)
        {
            var label = string.IsNullOrWhiteSpace(u.Label) ? $"{u.WeightKg:0.##} kg" : u.Label.Trim();
            var existing = u.Id.HasValue ? p.Packs.FirstOrDefault(x => x.Id == u.Id.Value) : null;
            if (existing == null)
            {
                existing = new PackSize { ProductId = p.Id };
                p.Packs.Add(existing);
                db.PackSizes.Add(existing);
            }
            existing.WeightKg = u.WeightKg;
            existing.Label = label;
            existing.Price = u.Price;
            existing.IsWholesale = u.IsWholesale;
            existing.MinOrderQty = Math.Max(1, u.MinOrderQty);
            existing.IsActive = u.IsActive;
            existing.SortOrder = u.SortOrder;
            keep.Add(existing.Id);
        }
        // Packs referenced by historical orders are kept but deactivated.
        foreach (var removed in p.Packs.Where(x => !keep.Contains(x.Id))) removed.IsActive = false;
    }

    private void SyncTiers(Product p, List<PriceTierUpsert> tiers)
    {
        var keep = new HashSet<Guid>();
        foreach (var u in tiers)
        {
            var existing = u.Id.HasValue ? p.Tiers.FirstOrDefault(x => x.Id == u.Id.Value) : null;
            if (existing == null)
            {
                existing = new PriceTier { ProductId = p.Id };
                p.Tiers.Add(existing);
                db.PriceTiers.Add(existing);
            }
            existing.Label = u.Label.Trim();
            existing.MinQuantity = u.MinQuantity;
            existing.MinTotalKg = u.MinTotalKg;
            existing.DiscountPercent = u.DiscountPercent;
            existing.IsActive = u.IsActive;
            keep.Add(existing.Id);
        }
        foreach (var removed in p.Tiers.Where(x => !keep.Contains(x.Id)).ToList())
        {
            p.Tiers.Remove(removed);
            db.PriceTiers.Remove(removed);
        }
    }

    public async Task DeactivateAsync(Guid id, CancellationToken ct)
    {
        var p = await db.Products.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Product not found.");
        p.IsActive = false;
        audit.Record("ProductDeactivated", "Product", p.Id.ToString(), new { p.Name });
        await db.SaveChangesAsync(ct);
    }

    public async Task<ProductDto> SetImageAsync(Guid id, string url, CancellationToken ct)
    {
        var p = await Query().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Product not found.");
        p.ImageUrl = url;
        audit.Record("ProductImageChanged", "Product", p.Id.ToString(), new { url });
        await db.SaveChangesAsync(ct);
        return p.ToDto();
    }

    public async Task<ProductDto> RestockAsync(Guid id, RestockRequest r, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var p = (await db.LockProductsAsync(new[] { id }, ct)).FirstOrDefault() ?? throw new NotFoundException("Product not found.");
        var newStock = p.StockKg + r.ChangeKg;
        if (newStock < 0) throw new AppException($"Stock cannot go below zero (current {p.StockKg} kg).");
        p.StockKg = newStock;
        p.UpdatedAt = DateTime.UtcNow;
        db.StockMovements.Add(new StockMovement { ProductId = p.Id, ChangeKg = r.ChangeKg, BalanceAfterKg = newStock, Reason = r.Reason.Trim(), UserId = current.UserId });
        audit.Record(r.ChangeKg >= 0 ? "StockAdded" : "StockReduced", "Product", p.Id.ToString(), new { p.Name, r.ChangeKg, newStock, r.Reason });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await notifier.StockUpdatedAsync(p.Id, p.StockKg);
        return await GetAsync(id.ToString(), true, ct);
    }

    public async Task<List<StockMovementDto>> MovementsAsync(Guid id, CancellationToken ct) =>
        await db.StockMovements.AsNoTracking().Where(m => m.ProductId == id).OrderByDescending(m => m.CreatedAt).Take(200)
            .Select(m => new StockMovementDto(m.Id, m.ChangeKg, m.BalanceAfterKg, m.Reason, m.OrderId, m.CreatedAt)).ToListAsync(ct);
}
