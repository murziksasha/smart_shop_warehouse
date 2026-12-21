using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record StockRowDto(
    Guid ProductId,
    string ProductName,
    string? Article,
    string? Barcode,
    string Unit,
    decimal Quantity,
    decimal ReservedQuantity,
    decimal Available,
    decimal AvgPurchasePrice,
    decimal RetailPrice,
    decimal StockValue,
    decimal? MinQty = null,
    decimal? MaxQty = null,
    bool IsLowStock = false
);

public record MovementRowDto(
    Guid Id,
    DateTime OccurredAt,
    Guid ProductId,
    string ProductName,
    string? Barcode,
    StockMovementKind Kind,
    decimal Quantity,
    decimal UnitCost,
    Guid DocumentId,
    string DocumentNumber,
    DocumentType DocumentType
);

[ApiController]
[Authorize]
[RequirePermission(Permissions.WarehouseView, Permissions.PosUse, Permissions.DocumentsView)]
[Route("api/warehouse")]
public class WarehouseController(AppDbContext db) : ControllerBase
{
    [HttpGet("stock")]
    public async Task<ActionResult> Stock(
        [FromQuery] Guid? warehouseId,
        [FromQuery] string? q,
        [FromQuery] bool lowOnly = false,
        [FromQuery] int? skip = null,
        [FromQuery] int? take = null)
    {
        // Wave 22: optional skip/take → paged envelope; without them → full list (compat)
        if (skip.HasValue || take.HasValue)
        {
            var page = await StockPageInternal(warehouseId, q, lowOnly, skip ?? 0, take ?? 50);
            return Ok(page);
        }

        var rows = await StockRowsInternal(warehouseId, q, lowOnly, null, null);
        return Ok(rows);
    }

    /// <summary>Wave 22: explicit paged stock.</summary>
    [HttpGet("stock/page")]
    public async Task<ActionResult> StockPage(
        [FromQuery] Guid? warehouseId,
        [FromQuery] string? q,
        [FromQuery] bool lowOnly = false,
        [FromQuery] int skip = 0,
        [FromQuery] int take = 50)
    {
        var page = await StockPageInternal(warehouseId, q, lowOnly, skip, take);
        return Ok(page);
    }

    private async Task<object> StockPageInternal(Guid? warehouseId, string? q, bool lowOnly, int skip, int take)
    {
        skip = Math.Max(0, skip);
        take = Math.Clamp(take, 1, 100);
        // For lowOnly we need limits — load all matching then filter/page in memory for correctness on SQLite
        var all = await StockRowsInternal(warehouseId, q, lowOnly, null, null);
        var total = all.Count;
        var items = all.Skip(skip).Take(take).ToList();
        return new { items, total, skip, take };
    }

    private async Task<List<StockRowDto>> StockRowsInternal(
        Guid? warehouseId, string? q, bool lowOnly, int? skip, int? take)
    {
        var query =
            from b in db.StockBalances
            join p in db.Products on b.ProductId equals p.Id
            select new { b, p };

        if (warehouseId.HasValue)
            query = query.Where(x => x.b.WarehouseId == warehouseId);

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(x =>
                x.p.Name.Contains(term) ||
                (x.p.Article != null && x.p.Article.Contains(term)) ||
                (x.p.Barcode != null && x.p.Barcode.Contains(term)));
        }

        var raw = await query
            .OrderBy(x => x.p.Name)
            .Select(x => new
            {
                x.p.Id,
                x.p.Name,
                x.p.Article,
                x.p.Barcode,
                x.p.Unit,
                x.b.WarehouseId,
                x.b.Quantity,
                x.b.ReservedQuantity,
                x.b.AvgPurchasePrice,
                x.p.RetailPrice
            })
            .ToListAsync();

        var whIds = warehouseId.HasValue
            ? new List<Guid> { warehouseId.Value }
            : raw.Select(r => r.WarehouseId).Distinct().ToList();
        var productIds = raw.Select(r => r.Id).Distinct().ToList();
        var limits = await db.StockLimits.AsNoTracking()
            .Where(l => whIds.Contains(l.WarehouseId) && productIds.Contains(l.ProductId))
            .ToListAsync();
        var limitMap = limits.ToDictionary(l => (l.WarehouseId, l.ProductId));

        var rows = raw.Select(x =>
        {
            limitMap.TryGetValue((x.WarehouseId, x.Id), out var lim);
            var min = lim?.MinQty;
            var max = lim?.MaxQty;
            var low = min.HasValue && x.Quantity <= min.Value;
            return new StockRowDto(
                x.Id,
                x.Name,
                x.Article,
                x.Barcode,
                x.Unit,
                x.Quantity,
                x.ReservedQuantity,
                x.Quantity - x.ReservedQuantity,
                x.AvgPurchasePrice,
                x.RetailPrice,
                x.Quantity * x.AvgPurchasePrice,
                min,
                max,
                low
            );
        }).AsEnumerable();

        if (lowOnly)
            rows = rows.Where(r => r.IsLowStock == true);

        var list = rows.ToList();
        if (skip.HasValue || take.HasValue)
        {
            var s = Math.Max(0, skip ?? 0);
            var t = Math.Clamp(take ?? 50, 1, 500);
            list = list.Skip(s).Take(t).ToList();
        }
        return list;
    }

    [HttpGet("movements")]
    public async Task<ActionResult<List<MovementRowDto>>> Movements(
        [FromQuery] Guid? warehouseId,
        [FromQuery] Guid? productId,
        [FromQuery] int take = 200)
    {
        var q =
            from m in db.StockMovements
            join p in db.Products on m.ProductId equals p.Id
            join d in db.Documents on m.DocumentId equals d.Id
            select new { m, p, d };

        if (warehouseId.HasValue)
            q = q.Where(x => x.m.WarehouseId == warehouseId);
        if (productId.HasValue)
            q = q.Where(x => x.m.ProductId == productId);

        var rows = await q
            .OrderByDescending(x => x.m.OccurredAt)
            .Take(take)
            .Select(x => new MovementRowDto(
                x.m.Id,
                x.m.OccurredAt,
                x.p.Id,
                x.p.Name,
                x.p.Barcode,
                x.m.Kind,
                x.m.Quantity,
                x.m.UnitCost,
                x.d.Id,
                x.d.Number,
                x.d.Type
            ))
            .ToListAsync();

        return Ok(rows);
    }

    /// <summary>Wave 43: stock for one product across warehouses (POS cart badge).</summary>
    [HttpGet("stock/by-product/{productId:guid}")]
    public async Task<ActionResult> StockByProduct(Guid productId)
    {
        var product = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == productId);
        if (product is null) return NotFound();

        var balances = await db.StockBalances.AsNoTracking()
            .Where(b => b.ProductId == productId)
            .ToListAsync();
        var warehouses = await db.Warehouses.AsNoTracking().ToListAsync();
        var limits = await db.StockLimits.AsNoTracking()
            .Where(l => l.ProductId == productId)
            .ToListAsync();

        var rows = warehouses.Select(w =>
        {
            var bal = balances.FirstOrDefault(b => b.WarehouseId == w.Id);
            var qty = bal?.Quantity ?? 0;
            var reserved = bal?.ReservedQuantity ?? 0;
            var lim = limits.FirstOrDefault(l => l.WarehouseId == w.Id);
            var min = lim?.MinQty;
            return new
            {
                warehouseId = w.Id,
                warehouseName = w.Name,
                quantity = qty,
                reservedQuantity = reserved,
                available = qty - reserved,
                minQty = min,
                isLow = min.HasValue && qty <= min.Value,
                isDefault = w.IsDefault
            };
        }).OrderByDescending(r => r.isDefault).ThenBy(r => r.warehouseName).ToList();

        return Ok(new
        {
            productId,
            productName = product.Name,
            barcode = product.Barcode,
            totalQty = rows.Sum(r => r.quantity),
            totalAvailable = rows.Sum(r => r.available),
            warehouses = rows
        });
    }

    [HttpGet("warehouses")]
    public async Task<ActionResult> Warehouses()
    {
        var items = await db.Warehouses
            .Include(w => w.AccountingCenter)
            .Select(w => new
            {
                w.Id,
                w.Name,
                w.IsDefault,
                AccountingCenterId = w.AccountingCenterId,
                AccountingCenterName = w.AccountingCenter!.Name
            })
            .ToListAsync();
        return Ok(items);
    }

    [HttpGet("centers")]
    public async Task<ActionResult> Centers()
    {
        var items = await db.AccountingCenters
            .Where(c => c.IsActive)
            .Select(c => new { c.Id, c.Name, c.Code, c.IsWarehouse })
            .ToListAsync();
        return Ok(items);
    }
}
