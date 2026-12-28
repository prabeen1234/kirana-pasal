using Microsoft.EntityFrameworkCore;
using RiceMill.Application.Common;
using RiceMill.Domain;

namespace RiceMill.Infrastructure;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IAppDbContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<OtpCode> OtpCodes => Set<OtpCode>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<PackSize> PackSizes => Set<PackSize>();
    public DbSet<PriceTier> PriceTiers => Set<PriceTier>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<Dispatch> Dispatches => Set<Dispatch>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<StoredFile> Files => Set<StoredFile>();
    public DbSet<SiteSetting> Settings => Set<SiteSetting>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<User>(e =>
        {
            e.HasIndex(x => x.Email).IsUnique();
            e.HasIndex(x => x.GoogleSubject).IsUnique();
            e.Property(x => x.CreditLimit).HasPrecision(14, 2);
            e.Property(x => x.LedgerBalance).HasPrecision(14, 2);
        });

        b.Entity<OtpCode>(e => e.HasIndex(x => new { x.UserId, x.Purpose, x.CreatedAt }));
        b.Entity<RefreshToken>(e => e.HasIndex(x => x.TokenHash).IsUnique());

        b.Entity<Product>(e =>
        {
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.StockKg).HasPrecision(14, 3);
            e.Property(x => x.LowStockThresholdKg).HasPrecision(14, 3);
            e.HasMany(x => x.Packs).WithOne(p => p.Product).HasForeignKey(p => p.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Tiers).WithOne().HasForeignKey(t => t.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<PackSize>(e =>
        {
            e.Property(x => x.WeightKg).HasPrecision(10, 3);
            e.Property(x => x.Price).HasPrecision(12, 2);
        });

        b.Entity<PriceTier>(e =>
        {
            e.Property(x => x.MinTotalKg).HasPrecision(10, 3);
            e.Property(x => x.DiscountPercent).HasPrecision(5, 2);
        });

        b.Entity<StockMovement>(e =>
        {
            e.HasIndex(x => new { x.ProductId, x.CreatedAt });
            e.Property(x => x.ChangeKg).HasPrecision(14, 3);
            e.Property(x => x.BalanceAfterKg).HasPrecision(14, 3);
        });

        b.Entity<Order>(e =>
        {
            e.HasIndex(x => x.OrderNumber).IsUnique();
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.Property(x => x.Subtotal).HasPrecision(14, 2);
            e.Property(x => x.DiscountTotal).HasPrecision(14, 2);
            e.Property(x => x.DeliveryCharge).HasPrecision(14, 2);
            e.Property(x => x.TaxAmount).HasPrecision(14, 2);
            e.Property(x => x.Total).HasPrecision(14, 2);
            e.Property(x => x.PaidAmount).HasPrecision(14, 2);
            e.Property(x => x.AdvanceAmount).HasPrecision(14, 2);
            e.Property(x => x.TotalWeightKg).HasPrecision(14, 3);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Items).WithOne().HasForeignKey(i => i.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Dispatch).WithOne().HasForeignKey<Dispatch>(d => d.OrderId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<OrderItem>(e =>
        {
            e.Property(x => x.WeightKg).HasPrecision(10, 3);
            e.Property(x => x.UnitListPrice).HasPrecision(12, 2);
            e.Property(x => x.DiscountPercent).HasPrecision(5, 2);
            e.Property(x => x.UnitPrice).HasPrecision(12, 2);
            e.Property(x => x.LineTotal).HasPrecision(14, 2);
        });

        b.Entity<Dispatch>(e => e.HasIndex(x => x.OrderId).IsUnique());

        b.Entity<Payment>(e =>
        {
            e.HasIndex(x => x.TransactionUuid).IsUnique();
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.Property(x => x.Amount).HasPrecision(14, 2);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<LedgerEntry>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.Property(x => x.Amount).HasPrecision(14, 2);
            e.Property(x => x.BalanceAfter).HasPrecision(14, 2);
        });

        b.Entity<AuditLog>(e => e.HasIndex(x => x.CreatedAt));
        b.Entity<StoredFile>(e => e.HasIndex(x => x.OrderId));
        b.Entity<SiteSetting>(e => e.HasKey(x => x.Key));
    }

    public async Task<User> LockUserAsync(Guid userId, CancellationToken ct = default)
        => await Users.FromSqlInterpolated($"SELECT * FROM \"Users\" WHERE \"Id\" = {userId} FOR UPDATE").FirstOrDefaultAsync(ct)
           ?? throw new NotFoundException("User not found.");

    public async Task<List<Product>> LockProductsAsync(IEnumerable<Guid> productIds, CancellationToken ct = default)
    {
        var ids = productIds.Distinct().OrderBy(x => x).ToArray();
        if (ids.Length == 0) return new List<Product>();
        return await Products.FromSqlInterpolated($"SELECT * FROM \"Products\" WHERE \"Id\" = ANY({ids}) ORDER BY \"Id\" FOR UPDATE").ToListAsync(ct);
    }

    public Task<Payment?> LockPaymentByUuidAsync(string transactionUuid, CancellationToken ct = default)
        => Payments.FromSqlInterpolated($"SELECT * FROM \"Payments\" WHERE \"TransactionUuid\" = {transactionUuid} FOR UPDATE").FirstOrDefaultAsync(ct);

    public Task<Order?> LockOrderAsync(Guid orderId, CancellationToken ct = default)
        => Orders.FromSqlInterpolated($"SELECT * FROM \"Orders\" WHERE \"Id\" = {orderId} FOR UPDATE").FirstOrDefaultAsync(ct);
}
