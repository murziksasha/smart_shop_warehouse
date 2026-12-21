using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;

namespace SoftForTorg.Server.Services;

public class PricingService(AppDbContext db)
{
    public async Task<decimal> ResolvePriceAsync(Guid productId, decimal quantity, bool wholesale, Guid? partnerId = null)
    {
        var product = await db.Products.Include(p => p.WholesaleTiers)
            .FirstOrDefaultAsync(p => p.Id == productId)
            ?? throw new InvalidOperationException("Товар не знайдено.");

        Partner? partner = null;
        if (partnerId.HasValue)
            partner = await db.Partners.FindAsync(partnerId.Value);

        var useWholesale = wholesale || (partner?.UseWholesale ?? false);

        if (useWholesale)
        {
            var tier = product.WholesaleTiers
                .Where(t => quantity >= t.MinQuantity)
                .OrderByDescending(t => t.MinQuantity)
                .FirstOrDefault();
            if (tier is not null) return Math.Round(tier.Price, 2, MidpointRounding.AwayFromZero);
            if (product.WholesalePrice.HasValue) return Math.Round(product.WholesalePrice.Value, 2, MidpointRounding.AwayFromZero);
        }

        // Акції %
        var now = DateTime.UtcNow;
        var promos = await db.PromoRules
            .Where(p => p.IsActive
                        && (p.ValidFrom == null || p.ValidFrom <= now)
                        && (p.ValidTo == null || p.ValidTo >= now)
                        && (p.ProductId == null || p.ProductId == productId)
                        && (p.ProductTypeId == null || p.ProductTypeId == product.ProductTypeId)
                        && (p.MinQuantity == null || quantity >= p.MinQuantity))
            .ToListAsync();

        var basePrice = product.RetailPrice;
        var price = basePrice;
        foreach (var promo in promos)
        {
            var candidate = promo.Kind switch
            {
                Shared.PromoKind.PercentOff => basePrice * (1 - Math.Clamp(promo.Value, 0m, 100m) / 100m),
                Shared.PromoKind.FixedOff => Math.Max(0, basePrice - promo.Value),
                Shared.PromoKind.QtyPrice => promo.Value,
                _ => basePrice
            };
            if (candidate < price) price = candidate;
        }

        return Math.Round(price, 2, MidpointRounding.AwayFromZero);
    }
}
