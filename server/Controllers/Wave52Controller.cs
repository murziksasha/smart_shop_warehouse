using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record FavoritesBody(List<Guid>? ProductIds);

/// <summary>Wave 52: stock-by-type, receipt share text, user favorites, ops snapshot.</summary>
[ApiController]
[Authorize]
[Route("api")]
public class Wave52Controller(
    AppDbContext db,
    PrintService print) : ControllerBase
{
    private Guid UserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }

    /// <summary>Inventory value grouped by product type (+ untyped).</summary>
    [HttpGet("reports/stock-by-type")]
    [RequirePermission(Permissions.ReportsView, Permissions.WarehouseView)]
    public async Task<ActionResult> StockByType()
    {
        var bals = await db.StockBalances.AsNoTracking()
            .Where(b => b.Quantity != 0)
            .Join(db.Products.AsNoTracking().Where(p => p.IsActive),
                b => b.ProductId, p => p.Id,
                (b, p) => new { p.Id, p.ProductTypeId, b.Quantity, b.AvgPurchasePrice, p.RetailPrice })
            .ToListAsync();

        var typeIds = bals.Where(r => r.ProductTypeId.HasValue).Select(r => r.ProductTypeId!.Value).Distinct().ToList();
        var typeNames = await db.ProductTypes.AsNoTracking()
            .Where(t => typeIds.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, t => t.Name);

        var items = bals
            .GroupBy(x => x.ProductTypeId)
            .Select(g =>
            {
                var tid = g.Key;
                var name = tid.HasValue && typeNames.TryGetValue(tid.Value, out var n) ? n : "Без виду";
                return new
                {
                    productTypeId = tid,
                    name,
                    sku = g.Select(x => x.Id).Distinct().Count(),
                    qty = g.Sum(x => x.Quantity),
                    costValue = Math.Round(g.Sum(x => x.Quantity * x.AvgPurchasePrice), 2),
                    retailValue = Math.Round(g.Sum(x => x.Quantity * x.RetailPrice), 2)
                };
            })
            .OrderByDescending(x => x.costValue)
            .ToList();

        return Ok(new
        {
            totalCost = items.Sum(x => x.costValue),
            totalRetail = items.Sum(x => x.retailValue),
            items
        });
    }

    /// <summary>Plain-text receipt for clipboard / messenger share.</summary>
    [HttpGet("print/receipt/{documentId:guid}/share-text")]
    [RequirePermission(Permissions.DocumentsView, Permissions.PosUse)]
    public async Task<ActionResult> ReceiptShareText(Guid documentId)
    {
        try
        {
            var model = await print.BuildReceiptAsync(documentId);
            var text = print.FormatReceiptText(model);
            return Ok(new
            {
                documentId,
                number = model.DocumentNumber,
                text,
                total = model.Total
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>Per-user favorite product IDs (AppSettings).</summary>
    [HttpGet("pos/favorites")]
    [RequirePermission(Permissions.PosUse)]
    public async Task<ActionResult> GetFavorites()
    {
        var key = FavKey(UserId());
        var row = await db.AppSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key);
        var ids = ParseGuids(row?.Value);
        var products = ids.Count == 0
            ? []
            : await db.Products.AsNoTracking()
                .Where(p => ids.Contains(p.Id) && p.IsActive)
                .Select(p => new
                {
                    p.Id,
                    p.Name,
                    p.Barcode,
                    p.Article,
                    p.Unit,
                    p.RetailPrice,
                    p.PurchasePrice
                })
                .ToListAsync();
        var map = products.ToDictionary(p => p.Id);
        var ordered = ids.Where(map.ContainsKey).Select(id => map[id]).ToList();
        return Ok(new { productIds = ids, products = ordered });
    }

    [HttpPut("pos/favorites")]
    [RequirePermission(Permissions.PosUse)]
    public async Task<ActionResult> PutFavorites([FromBody] FavoritesBody body)
    {
        var ids = (body.ProductIds ?? []).Distinct().Take(24).ToList();
        var key = FavKey(UserId());
        var json = JsonSerializer.Serialize(ids);
        var row = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == key);
        if (row is null) db.AppSettings.Add(new AppSetting { Key = key, Value = json });
        else row.Value = json;
        await db.SaveChangesAsync();
        return await GetFavorites();
    }

    /// <summary>Toggle one product in user favorites.</summary>
    [HttpPost("pos/favorites/{productId:guid}/toggle")]
    [RequirePermission(Permissions.PosUse)]
    public async Task<ActionResult> ToggleFavorite(Guid productId)
    {
        var key = FavKey(UserId());
        var row = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == key);
        var ids = ParseGuids(row?.Value);
        if (ids.Contains(productId))
            ids.Remove(productId);
        else
        {
            ids.Insert(0, productId);
            ids = ids.Distinct().Take(24).ToList();
        }
        var json = JsonSerializer.Serialize(ids);
        if (row is null) db.AppSettings.Add(new AppSetting { Key = key, Value = json });
        else row.Value = json;
        await db.SaveChangesAsync();
        return Ok(new { productId, favorited = ids.Contains(productId), productIds = ids });
    }

    /// <summary>Compact ops snapshot for dashboard strip.</summary>
    [HttpGet("ops/snapshot")]
    [RequirePermission(Permissions.ReportsView, Permissions.PosUse, Permissions.DocumentsView)]
    public async Task<ActionResult> OpsSnapshot()
    {
        var today = DateTime.UtcNow.Date;
        var drafts = await db.Documents.CountAsync(d => d.Status == DocumentStatus.Draft);
        var openShifts = await db.CashShifts.CountAsync(s => s.IsOpen);
        var salesToday = await db.Documents.CountAsync(d =>
            d.Type == DocumentType.Sale && d.Status == DocumentStatus.Posted
            && d.PostedAt >= today);
        var offlinePending = await db.OfflineQueue.CountAsync(x => x.Status == OfflineQueueStatus.Pending);
        var offlineFailed = await db.OfflineQueue.CountAsync(x => x.Status == OfflineQueueStatus.Failed);
        var held = await db.HeldReceipts.CountAsync(h => h.ExpiresAt == null || h.ExpiresAt > DateTime.UtcNow);

        return Ok(new
        {
            drafts,
            openShifts,
            salesToday,
            offlinePending,
            offlineFailed,
            held,
            utc = DateTime.UtcNow
        });
    }

    static string FavKey(Guid userId) => "pos.fav." + userId.ToString("N");

    static List<Guid> ParseGuids(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<Guid>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }
}
