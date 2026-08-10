using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record HeldRenameRequest(string? Label);
public record QuickPartnerRequest(string Name, string? Phone = null, string? DiscountCardCode = null);
public record StockBatchRequest(List<Guid> ProductIds, Guid? WarehouseId = null);

/// <summary>Wave 48: batch stock, held rename, quick partner, movements CSV.</summary>
[ApiController]
[Authorize]
[Route("api")]
public class Wave48Controller(
    AppDbContext db,
    HeldReceiptService held) : ControllerBase
{
    private Guid UserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }

    /// <summary>Batch available stock for many products (POS cart — avoids N+1).</summary>
    [HttpPost("warehouse/stock/batch")]
    [RequirePermission(Permissions.WarehouseView, Permissions.PosUse)]
    public async Task<ActionResult> StockBatch([FromBody] StockBatchRequest body)
    {
        var ids = (body.ProductIds ?? []).Distinct().Take(80).ToList();
        if (ids.Count == 0)
            return Ok(new { items = Array.Empty<object>(), warehouseId = body.WarehouseId });

        var balances = await db.StockBalances.AsNoTracking()
            .Where(b => ids.Contains(b.ProductId))
            .ToListAsync();

        var items = ids.Select(pid =>
        {
            IEnumerable<StockBalance> bal = balances.Where(b => b.ProductId == pid);
            if (body.WarehouseId.HasValue)
                bal = bal.Where(b => b.WarehouseId == body.WarehouseId);
            var qty = bal.Sum(b => b.Quantity);
            var reserved = bal.Sum(b => b.ReservedQuantity);
            return new
            {
                productId = pid,
                quantity = qty,
                reservedQuantity = reserved,
                available = qty - reserved
            };
        }).ToList();

        return Ok(new { warehouseId = body.WarehouseId, items });
    }

    /// <summary>Rename held receipt (server).</summary>
    [HttpPatch("pos/held/{id:guid}")]
    [RequirePermission(Permissions.PosUse)]
    public async Task<ActionResult> RenameHeld(Guid id, [FromBody] HeldRenameRequest body)
    {
        var row = await held.RenameAsync(id, UserId(), body.Label);
        return row is null ? NotFound() : Ok(row);
    }

    /// <summary>Quick create customer from POS (name required).</summary>
    [HttpPost("partners/quick")]
    [RequirePermission(Permissions.PartnersEdit, Permissions.PosUse)]
    public async Task<ActionResult> QuickPartner([FromBody] QuickPartnerRequest body)
    {
        if (string.IsNullOrWhiteSpace(body.Name))
            return BadRequest(new { message = "Імʼя обовʼязкове" });

        var p = new Partner
        {
            Name = body.Name.Trim(),
            Kind = PartnerKind.Customer,
            Phone = string.IsNullOrWhiteSpace(body.Phone) ? null : body.Phone.Trim(),
            DiscountCardCode = string.IsNullOrWhiteSpace(body.DiscountCardCode)
                ? null
                : body.DiscountCardCode.Trim(),
            IsActive = true
        };
        db.Partners.Add(p);
        await db.SaveChangesAsync();
        return Ok(new
        {
            id = p.Id,
            name = p.Name,
            kind = (int)p.Kind,
            phone = p.Phone,
            discountCardCode = p.DiscountCardCode,
            discountPercent = p.DiscountPercent,
            bonusBalance = p.BonusBalance,
            isActive = p.IsActive
        });
    }

    /// <summary>Stock movements CSV export.</summary>
    [HttpGet("warehouse/movements/export")]
    [RequirePermission(Permissions.WarehouseView, Permissions.ReportsView)]
    public async Task<IActionResult> MovementsExport(
        [FromQuery] Guid? warehouseId = null,
        [FromQuery] Guid? productId = null,
        [FromQuery] int take = 5000)
    {
        take = Math.Clamp(take, 1, 20_000);
        var q =
            from m in db.StockMovements.AsNoTracking()
            join p in db.Products.AsNoTracking() on m.ProductId equals p.Id
            join d in db.Documents.AsNoTracking() on m.DocumentId equals d.Id
            select new { m, p, d };
        if (warehouseId.HasValue)
            q = q.Where(x => x.m.WarehouseId == warehouseId);
        if (productId.HasValue)
            q = q.Where(x => x.m.ProductId == productId);

        var rows = await q.OrderByDescending(x => x.m.OccurredAt).Take(take).ToListAsync();
        var sb = new StringBuilder();
        sb.AppendLine("occurredAt;product;barcode;kind;quantity;unitCost;document;docType");
        foreach (var x in rows)
        {
            sb.Append(x.m.OccurredAt.ToString("o")).Append(';')
                .Append(Csv(x.p.Name)).Append(';')
                .Append(Csv(x.p.Barcode)).Append(';')
                .Append(x.m.Kind.ToString()).Append(';')
                .Append(x.m.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(';')
                .Append(x.m.UnitCost.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(';')
                .Append(Csv(x.d.Number)).Append(';')
                .Append(x.d.Type.ToString()).AppendLine();
        }
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8", $"movements-{DateTime.UtcNow:yyyyMMddHHmm}.csv");
    }

    static string Csv(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        if (s.Contains(';') || s.Contains('"') || s.Contains('\n'))
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        return s;
    }
}
