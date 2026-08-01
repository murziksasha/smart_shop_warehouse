using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;

namespace SoftForTorg.Server.Services;

public class PriceHistoryService(AppDbContext db)
{
    public void Track(
        Product product,
        decimal oldPurchase,
        decimal oldRetail,
        decimal? oldWholesale,
        string source,
        Guid? userId)
    {
        if (product.PurchasePrice == oldPurchase
            && product.RetailPrice == oldRetail
            && product.WholesalePrice == oldWholesale)
            return;

        db.PriceHistories.Add(new PriceHistory
        {
            ProductId = product.Id,
            OldPurchase = oldPurchase,
            NewPurchase = product.PurchasePrice,
            OldRetail = oldRetail,
            NewRetail = product.RetailPrice,
            OldWholesale = oldWholesale,
            NewWholesale = product.WholesalePrice,
            Source = source,
            UserId = userId
        });
    }

    public async Task<List<object>> ListAsync(Guid? productId, int take = 100)
    {
        var q = db.PriceHistories.AsNoTracking().Include(h => h.Product).AsQueryable();
        if (productId is { } id)
            q = q.Where(h => h.ProductId == id);

        var rows = await q.OrderByDescending(h => h.ChangedAt).Take(take).ToListAsync();
        return rows.Select(h => (object)new
        {
            h.Id,
            h.ProductId,
            productName = h.Product?.Name,
            h.OldPurchase,
            h.NewPurchase,
            h.OldRetail,
            h.NewRetail,
            h.OldWholesale,
            h.NewWholesale,
            h.Source,
            h.UserId,
            h.ChangedAt
        }).ToList();
    }
}
