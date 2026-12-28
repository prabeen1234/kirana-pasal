using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using RiceMill.Application.Common;
using RiceMill.Domain;

namespace RiceMill.Infrastructure;

public static class DbSeeder
{
    public static async Task SeedAsync(AppDbContext db, IPasswordHasher hasher, string? adminEmail, string? adminPassword)
    {
        var creator = db.Database.GetService<Microsoft.EntityFrameworkCore.Storage.IRelationalDatabaseCreator>();
        if (!await creator.ExistsAsync())
            await creator.CreateAsync();
        try
        {
            await db.Users.AnyAsync();
        }
        catch
        {
            await creator.CreateTablesAsync();
        }

        var email = (adminEmail ?? "admin@ricemill.local").Trim().ToLowerInvariant();
        if (!await db.Users.AnyAsync(u => u.Email == email))
        {
            db.Users.Add(new User
            {
                Email = email, FullName = "Mill Admin", Phone = "+977-9800000001",
                PasswordHash = hasher.Hash(string.IsNullOrWhiteSpace(adminPassword) ? "Admin@12345" : adminPassword),
                Role = UserRole.Admin, EmailVerified = true, RequireAdminOtp = false
            });
        }

        const string buyerEmail = "buyer@ricemill.local";
        if (!await db.Users.AnyAsync(u => u.Email == buyerEmail))
        {
            db.Users.Add(new User
            {
                Email = buyerEmail, FullName = "Sita Kirana Pasal", Phone = "+977-9800000002",
                Address = "Traffic Chowk, Butwal", BusinessName = "Sita Kirana Pasal",
                PasswordHash = hasher.Hash("Buyer@12345"), Role = UserRole.Buyer, EmailVerified = true,
                CreditApproved = true, CreditLimit = 250000, CreditDays = 30
            });
        }

        if (!await db.Products.AnyAsync())
        {
            var varieties = new[]
            {
                ("Mansuli Rice", "mansuli-rice", "मन्सुली चामल", "Everyday soft Nepali rice, ideal for daily meals.", "Daily", 2500m, 88m),
                ("Sona Mansuli", "sona-mansuli", "सोना मन्सुली", "Premium aged Sona Mansuli with light aroma and fluffy texture.", "Premium", 3200m, 95m),
                ("Basmati Extra Long", "basmati-extra-long", "बासमती चामल", "Aromatic long-grain Basmati for biryani and pulao.", "Basmati", 1800m, 165m),
                ("Jeera Masino", "jeera-masino", "जिरा मसिनो", "Fine-grain Terai Jeera Masino rice — customer favourite.", "Fine Grain", 4000m, 118m),
                ("Pokhreli Jethobudho", "pokhreli-jethobudho", "पोखरेली जेठोबुढो", "Traditional fragrant heirloom rice from Pokhara valley.", "Heritage", 900m, 185m),
                ("Steam Boiled Rice", "steam-boiled-rice", "उसना चामल", "Nutritious parboiled steam rice for homes and hotels.", "Boiled", 3000m, 82m),
            };
            foreach (var (name, slug, np, desc, cat, stock, perKg) in varieties)
            {
                var p = new Product
                {
                    Name = name, Slug = slug, NepaliName = np, Description = desc, Category = cat,
                    StockKg = stock, LowStockThresholdKg = 300, IsActive = true
                };
                var packs = new (decimal kg, string label, bool wholesale, int order)[]
                {
                    (1, "1 kg", false, 1),
                    (2, "2 kg", false, 2),
                    (5, "5 kg", false, 3),
                    (10, "10 kg", false, 4),
                    (25, "25 kg sack", true, 5),
                    (50, "50 kg sack", true, 6),
                };
                foreach (var (kg, label, ws, ord) in packs)
                {
                    var factor = ws ? 0.96m : 1m;
                    p.Packs.Add(new PackSize
                    {
                        WeightKg = kg, Label = label, Price = Math.Round(kg * perKg * factor, 0),
                        IsWholesale = ws, MinOrderQty = 1, IsActive = true, SortOrder = ord
                    });
                }
                p.Tiers.Add(new PriceTier { Label = "10+ bags (3% off)", MinQuantity = 10, DiscountPercent = 3, IsActive = true });
                p.Tiers.Add(new PriceTier { Label = "100+ kg (5% off)", MinTotalKg = 100, DiscountPercent = 5, IsActive = true });
                p.Tiers.Add(new PriceTier { Label = "500+ kg (8% off)", MinTotalKg = 500, DiscountPercent = 8, IsActive = true });
                db.Products.Add(p);
                db.StockMovements.Add(new StockMovement { ProductId = p.Id, ChangeKg = stock, BalanceAfterKg = stock, Reason = "Opening seed stock" });
            }
        }

        await db.SaveChangesAsync();
    }
}
