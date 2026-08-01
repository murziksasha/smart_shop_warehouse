using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record CenterInput(string Name, string Code, bool IsWarehouse, bool IsActive = true);
public record WarehouseInput(Guid AccountingCenterId, string Name, bool IsDefault = false);

[ApiController]
[Authorize]
[RequirePermission(Permissions.NetworkManage, Permissions.SettingsManage)]
[Route("api/network")]
public class NetworkController(AppDbContext db) : ControllerBase
{
    [HttpGet("tree")]
    public async Task<ActionResult> Tree()
    {
        var centers = await db.AccountingCenters
            .Include(c => c.Warehouses)
            .OrderBy(c => c.Code)
            .Select(c => new
            {
                c.Id,
                c.Name,
                c.Code,
                c.IsWarehouse,
                c.IsActive,
                Warehouses = c.Warehouses.Select(w => new { w.Id, w.Name, w.IsDefault })
            })
            .ToListAsync();
        return Ok(centers);
    }

    [HttpPost("centers")]
    public async Task<ActionResult> CreateCenter([FromBody] CenterInput input)
    {
        if (await db.AccountingCenters.AnyAsync(c => c.Code == input.Code.Trim()))
            return BadRequest(new { message = "Код центру вже існує" });

        var companyId = await db.Companies.Select(c => c.Id).FirstAsync();
        var center = new AccountingCenter
        {
            CompanyId = companyId,
            Name = input.Name.Trim(),
            Code = input.Code.Trim().ToUpperInvariant(),
            IsWarehouse = input.IsWarehouse,
            IsActive = input.IsActive
        };
        db.AccountingCenters.Add(center);
        db.Warehouses.Add(new Warehouse
        {
            AccountingCenterId = center.Id,
            Name = input.IsWarehouse ? input.Name.Trim() : $"Склад {input.Name.Trim()}",
            IsDefault = true
        });
        await db.SaveChangesAsync();
        return Ok(new { center.Id, center.Name, center.Code });
    }

    [HttpPost("warehouses")]
    public async Task<ActionResult> CreateWarehouse([FromBody] WarehouseInput input)
    {
        if (await db.AccountingCenters.FindAsync(input.AccountingCenterId) is null)
            return BadRequest(new { message = "Центр обліку не знайдено" });

        if (input.IsDefault)
        {
            var existing = await db.Warehouses.Where(w => w.AccountingCenterId == input.AccountingCenterId).ToListAsync();
            foreach (var w in existing) w.IsDefault = false;
        }

        var wh = new Warehouse
        {
            AccountingCenterId = input.AccountingCenterId,
            Name = input.Name.Trim(),
            IsDefault = input.IsDefault
        };
        db.Warehouses.Add(wh);
        await db.SaveChangesAsync();
        return Ok(new { wh.Id, wh.Name, wh.AccountingCenterId, wh.IsDefault });
    }

    [HttpGet("stock-matrix")]
    public async Task<ActionResult> StockMatrix([FromQuery] string? q)
    {
        var warehouses = await db.Warehouses.Include(w => w.AccountingCenter).OrderBy(w => w.Name).ToListAsync();
        var productsQ = db.Products.Where(p => p.IsActive);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            productsQ = productsQ.Where(p => p.Name.Contains(term) || (p.Barcode != null && p.Barcode.Contains(term)));
        }
        var products = await productsQ.OrderBy(p => p.Name).Take(100).ToListAsync();
        var balances = await db.StockBalances.ToListAsync();

        var rows = products.Select(p => new
        {
            productId = p.Id,
            name = p.Name,
            barcode = p.Barcode,
            cells = warehouses.Select(w =>
            {
                var b = balances.FirstOrDefault(x => x.WarehouseId == w.Id && x.ProductId == p.Id);
                return new
                {
                    warehouseId = w.Id,
                    warehouseName = w.Name,
                    qty = b?.Quantity ?? 0,
                    reserved = b?.ReservedQuantity ?? 0,
                    available = (b?.Quantity ?? 0) - (b?.ReservedQuantity ?? 0)
                };
            })
        });

        return Ok(new
        {
            warehouses = warehouses.Select(w => new { w.Id, w.Name, center = w.AccountingCenter?.Name }),
            rows
        });
    }
}
