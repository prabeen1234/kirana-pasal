using RiceMill.Domain;

namespace RiceMill.Application.Services;

public record LinePrice(decimal UnitListPrice, decimal DiscountPercent, decimal UnitPrice, decimal LineTotal, decimal TotalKg);

/// <summary>Pure pricing logic (unit-testable). Best matching tier wins; tiers never stack.</summary>
public static class PricingCalculator
{
    public static decimal ResolveDiscountPercent(PackSize pack, int quantity, IEnumerable<PriceTier> tiers)
    {
        var totalKg = pack.WeightKg * quantity;
        return tiers
            .Where(t => t.IsActive && t.DiscountPercent > 0 &&
                        ((t.MinQuantity.HasValue && quantity >= t.MinQuantity.Value) ||
                         (t.MinTotalKg.HasValue && totalKg >= t.MinTotalKg.Value)))
            .Select(t => Math.Min(t.DiscountPercent, 90m))
            .DefaultIfEmpty(0m)
            .Max();
    }

    public static LinePrice PriceLine(PackSize pack, int quantity, IEnumerable<PriceTier> tiers)
    {
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        var pct = ResolveDiscountPercent(pack, quantity, tiers);
        var unit = Math.Round(pack.Price * (1 - pct / 100m), 2, MidpointRounding.AwayFromZero);
        return new LinePrice(pack.Price, pct, unit, unit * quantity, pack.WeightKg * quantity);
    }

    public static decimal DeliveryCharge(DeliveryMode mode, decimal totalKg, decimal flatCharge, decimal freeAboveKg)
        => mode == DeliveryMode.Pickup ? 0 : (freeAboveKg > 0 && totalKg >= freeAboveKg ? 0 : flatCharge);
}
