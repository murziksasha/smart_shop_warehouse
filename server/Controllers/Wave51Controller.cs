using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record PromoCartLine(Guid ProductId, decimal Quantity, decimal Price, decimal DiscountPercent = 0);
public record PromoApplyRequest(List<PromoCartLine>? Lines, Guid? PromoId = null);

/// <summary>Wave 51: promos on POS, dead stock, barcode check, offline stats.</summary>
[ApiController]
[Authorize]
[Route("api")]
public class Wave51Controller(
    AppDbContext db,
    PricingService pricing) : ControllerBase
{
    private Guid UserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }

    /// <summary>Active promos for POS chips.</summary>
    [HttpGet("pos/promos")]
    [RequirePermission(Permissions.PosUse, Permissions.PartnersView)]
    public async Task<ActionResult> ActivePromos()
    {
        var now = DateTime.UtcNow;
        var list = await db.PromoRules.AsNoTracking()
            .Where(p => p.IsActive
                        && (p.ValidFrom == null || p.ValidFrom <= now)
                        && (p.ValidTo == null || p.ValidTo >= now))
            .OrderBy(p => p.Name)
            .Take(40)
            .Select(p => new
            {
                p.Id,
                p.Name,
                kind = (int)p.Kind,
                kindName = p.Kind.ToString(),
                p.Value,
                p.ProductId,
                p.ProductTypeId,
                p.MinQuantity
            })
            .ToListAsync();
        return Ok(new { items = list });
    }

    /// <summary>
    /// Apply best/selected promo to cart lines → suggested discountPercent / price.
    /// Does not mutate DB — client applies result.
    /// </summary>
    [HttpPost("pos/promos/apply")]
    [RequirePermission(Permissions.PosUse)]
    public async Task<ActionResult> ApplyPromo([FromBody] PromoApplyRequest body)
    {
        var lines = body.Lines ?? [];
        if (lines.Count == 0)
            return Ok(new { lines = Array.Empty<object>(), promoId = (Guid?)null, promoName = (string?)null });

        var now = DateTime.UtcNow;
        var promosQ = db.PromoRules.AsNoTracking()
            .Where(p => p.IsActive
                        && (p.ValidFrom == null || p.ValidFrom <= now)
                        && (p.ValidTo == null || p.ValidTo >= now));
        if (body.PromoId.HasValue)
            promosQ = promosQ.Where(p => p.Id == body.PromoId);
        var promos = await promosQ.ToListAsync();

        var productIds = lines.Select(l => l.ProductId).Distinct().ToList();
        var products = await db.Products.AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id);

        Domain.PromoRule? selectedPromo = body.PromoId.HasValue
            ? promos.FirstOrDefault(p => p.Id == body.PromoId)
            : null;

        static (decimal newPrice, decimal discPct) EvalPromo(Domain.PromoRule p, decimal basePrice) => p.Kind switch
        {
            PromoKind.PercentOff => (basePrice, Math.Clamp(p.Value, 0, 100)),
            PromoKind.FixedOff => (
                Math.Max(0, basePrice - p.Value),
                basePrice > 0 ? Math.Round((1 - Math.Max(0, basePrice - p.Value) / basePrice) * 100m, 2, MidpointRounding.AwayFromZero) : 0),
            PromoKind.QtyPrice => (p.Value, 0),
            _ => (basePrice, 0)
        };

        Domain.PromoRule? firstApplied = selectedPromo;
        var result = new List<object>();
        foreach (var l in lines)
        {
            products.TryGetValue(l.ProductId, out var product);
            var basePrice = l.Price > 0 ? l.Price : (product?.RetailPrice ?? 0);
            var qty = l.Quantity <= 0 ? 1 : l.Quantity;

            var eligible = promos.Where(p =>
                (p.ProductId == null || p.ProductId == l.ProductId)
                && (p.ProductTypeId == null || p.ProductTypeId == product?.ProductTypeId)
                && (p.MinQuantity == null || qty >= p.MinQuantity));

            Domain.PromoRule? promo = selectedPromo is not null
                ? (eligible.Any(p => p.Id == selectedPromo.Id) ? selectedPromo : null)
                : eligible
                    .Select(p =>
                    {
                        var (np, dp) = EvalPromo(p, basePrice);
                        var netUnit = np * (1m - dp / 100m);
                        return (Promo: p, NetUnit: netUnit);
                    })
                    .OrderBy(x => x.NetUnit)
                    .Select(x => x.Promo)
                    .FirstOrDefault();

            decimal newPrice = basePrice;
            decimal discPct = l.DiscountPercent;
            string? promoName = null;

            if (promo is not null)
            {
                firstApplied ??= promo;
                promoName = promo.Name;
                (newPrice, discPct) = EvalPromo(promo, basePrice);
            }

            result.Add(new
            {
                productId = l.ProductId,
                quantity = qty,
                price = Math.Round(newPrice, 2, MidpointRounding.AwayFromZero),
                discountPercent = discPct,
                promoName,
                promoId = promo?.Id
            });
        }

        return Ok(new
        {
            promoId = firstApplied?.Id,
            promoName = firstApplied?.Name,
            lines = result
        });
    }

    /// <summary>Products with stock but no sales in N days (slow / dead).</summary>
    [HttpGet("reports/dead-stock")]
    [RequirePermission(Permissions.ReportsView, Permissions.WarehouseView)]
    public async Task<ActionResult> DeadStock([FromQuery] int days = 30, [FromQuery] int take = 30)
    {
        days = Math.Clamp(days, 7, 365);
        take = Math.Clamp(take, 1, 100);
        var since = DateTime.UtcNow.Date.AddDays(-days);

        var soldIds = await db.Documents.AsNoTracking()
            .Where(d => d.Type == DocumentType.Sale && d.Status == DocumentStatus.Posted
                        && d.PostedAt >= since)
            .SelectMany(d => d.Lines.Select(l => l.ProductId))
            .Distinct()
            .ToListAsync();

        var soldSet = soldIds.ToHashSet();

        var balRows = await db.StockBalances.AsNoTracking()
            .Where(b => b.Quantity > 0)
            .Select(b => new { b.ProductId, b.Quantity, b.AvgPurchasePrice })
            .ToListAsync();

        var candidates = balRows
            .Where(b => !soldSet.Contains(b.ProductId))
            .GroupBy(b => b.ProductId)
            .Select(g => new { ProductId = g.Key, Qty = g.Sum(x => x.Quantity), Value = g.Sum(x => x.Quantity * x.AvgPurchasePrice) })
            .OrderByDescending(b => b.Value)
            .Take(take)
            .ToList();

        var ids = candidates.Select(c => c.ProductId).ToList();
        var products = await db.Products.AsNoTracking()
            .Where(p => ids.Contains(p.Id) && p.IsActive)
            .ToDictionaryAsync(p => p.Id);

        var items = candidates
            .Where(c => products.ContainsKey(c.ProductId))
            .Select(c =>
            {
                var p = products[c.ProductId];
                return new
                {
                    productId = c.ProductId,
                    name = p.Name,
                    barcode = p.Barcode,
                    article = p.Article,
                    qty = c.Qty,
                    stockValue = Math.Round(c.Value, 2),
                    retailPrice = p.RetailPrice
                };
            })
            .ToList();

        return Ok(new { days, since, count = items.Count, items });
    }

    /// <summary>Check if barcode is free (for product create/edit).</summary>
    [HttpGet("products/barcode-check")]
    [RequirePermission(Permissions.ProductsView, Permissions.ProductsEdit, Permissions.PosUse)]
    public async Task<ActionResult> BarcodeCheck([FromQuery] string code, [FromQuery] Guid? excludeId = null)
    {
        code = (code ?? "").Trim();
        if (string.IsNullOrEmpty(code))
            return BadRequest(new { message = "Порожній код", available = false });

        var q = db.Products.AsNoTracking().Where(p => p.Barcode == code && p.IsActive);
        if (excludeId.HasValue)
            q = q.Where(p => p.Id != excludeId);
        var hit = await q.Select(p => new { p.Id, p.Name }).FirstOrDefaultAsync();
        return Ok(new
        {
            code,
            available = hit is null,
            existingId = hit?.Id,
            existingName = hit?.Name
        });
    }

    /// <summary>Offline queue summary for POS / admin.</summary>
    [HttpGet("offline/stats")]
    [RequirePermission(Permissions.PosUse, Permissions.SettingsManage)]
    public async Task<ActionResult> OfflineStats()
    {
        var pending = await db.OfflineQueue.CountAsync(x => x.Status == OfflineQueueStatus.Pending);
        var failed = await db.OfflineQueue.CountAsync(x => x.Status == OfflineQueueStatus.Failed);
        var processed = await db.OfflineQueue.CountAsync(x => x.Status == OfflineQueueStatus.Processed);
        var recentFailed = await db.OfflineQueue.AsNoTracking()
            .Where(x => x.Status == OfflineQueueStatus.Failed)
            .OrderByDescending(x => x.ProcessedAt)
            .Take(5)
            .Select(x => new { x.Id, x.ClientKey, x.Error, x.ProcessedAt })
            .ToListAsync();
        return Ok(new { pending, failed, processed, recentFailed });
    }

    /// <summary>Resolve price with promos (single line helper).</summary>
    /// <remarks>Offline process remains POST /api/offline/process (OfflineController).</remarks>
    [HttpGet("pos/price")]
    [RequirePermission(Permissions.PosUse)]
    public async Task<ActionResult> ResolvePrice(
        [FromQuery] Guid productId,
        [FromQuery] decimal qty = 1,
        [FromQuery] bool wholesale = false,
        [FromQuery] Guid? partnerId = null)
    {
        try
        {
            var price = await pricing.ResolvePriceAsync(productId, qty <= 0 ? 1 : qty, wholesale, partnerId);
            return Ok(new { productId, qty, price, wholesale });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
