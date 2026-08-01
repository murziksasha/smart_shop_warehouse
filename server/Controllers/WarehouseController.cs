using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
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
    decimal StockValue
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
[Route("api/warehouse")]
public class WarehouseController(AppDbContext db) : ControllerBase
{
    [HttpGet("stock")]
    public async Task<ActionResult<List<StockRowDto>>> Stock([FromQuery] Guid? warehouseId, [FromQuery] string? q)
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

        var rows = await query
            .OrderBy(x => x.p.Name)
            .Select(x => new StockRowDto(
                x.p.Id,
                x.p.Name,
                x.p.Article,
                x.p.Barcode,
                x.p.Unit,
                x.b.Quantity,
                x.b.ReservedQuantity,
                x.b.Quantity - x.b.ReservedQuantity,
                x.b.AvgPurchasePrice,
                x.p.RetailPrice,
                x.b.Quantity * x.b.AvgPurchasePrice
            ))
            .ToListAsync();

        return Ok(rows);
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
