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
            if (tier is not null) return tier.Price;
            if (product.WholesalePrice.HasValue) return product.WholesalePrice.Value;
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

        var price = product.RetailPrice;
        foreach (var promo in promos)
        {
            price = promo.Kind switch
            {
                Shared.PromoKind.PercentOff => price * (1 - promo.Value / 100m),
                Shared.PromoKind.FixedOff => Math.Max(0, price - promo.Value),
                Shared.PromoKind.QtyPrice => promo.Value,
                _ => price
            };
        }

        return Math.Round(price, 2, MidpointRounding.AwayFromZero);
    }
}
