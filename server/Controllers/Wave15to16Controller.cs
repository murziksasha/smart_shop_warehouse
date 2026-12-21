using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record HeldSaveRequest(string? ClientKey, string PayloadJson, Guid? WarehouseId, Guid? PartnerId, string? Label);
public record CashBookIn(Guid AccountingCenterId, string Kind, decimal Amount, string Description);
public record SettlementIn(Guid PartnerId, decimal Amount, string Kind, string? Comment);
public record DistributeRequest(Guid SourceWarehouseId, List<DistributionService.DistTarget> Targets, string? Comment);
public record CsvExportRequest(string? Q);

[ApiController]
[Authorize]
[Route("api")]
public class Wave15to16Controller(
    SoftForTorg.Server.Data.AppDbContext db,
    HeldReceiptService held,
    CashBookService cashBook,
    SettlementService settlements,
    DistributionService distribution) : ControllerBase
{
    private Guid UserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }

    // ── Wave 15 held ──
    [HttpGet("pos/held")]
    [RequirePermission(Permissions.PosUse)]
    public async Task<ActionResult> ListHeld() => Ok(await held.ListAsync(UserId()));

    [HttpPost("pos/held")]
    [RequirePermission(Permissions.PosUse)]
    public async Task<ActionResult> SaveHeld([FromBody] HeldSaveRequest body)
    {
        var h = await held.SaveAsync(UserId(), body.ClientKey ?? Guid.NewGuid().ToString("N"),
            body.PayloadJson, body.WarehouseId, body.PartnerId, body.Label);
        return Ok(new { h.Id, h.ClientKey, h.Label, h.CreatedAt });
    }

    [HttpGet("pos/held/{id:guid}")]
    [RequirePermission(Permissions.PosUse)]
    public async Task<ActionResult> GetHeld(Guid id)
    {
        var h = await held.GetAsync(id, UserId());
        return h is null ? NotFound() : Ok(h);
    }

    [HttpDelete("pos/held/{id:guid}")]
    [RequirePermission(Permissions.PosUse)]
    public async Task<ActionResult> DeleteHeld(Guid id)
    {
        await held.DeleteAsync(id, UserId());
        return Ok(new { ok = true });
    }

    /// <summary>Wave 43: clear all held receipts for current user.</summary>
    [HttpDelete("pos/held")]
    [RequirePermission(Permissions.PosUse)]
    public async Task<ActionResult> ClearHeld()
    {
        var n = await held.ClearAllAsync(UserId());
        return Ok(new { ok = true, removed = n });
    }

    // ── Wave 16 cash book ──
    [HttpGet("finance/cashbook")]
    [RequirePermission(Permissions.FinanceView, Permissions.ReportsView)]
    public async Task<ActionResult> CashBook([FromQuery] Guid? centerId, [FromQuery] DateTime? from, [FromQuery] DateTime? to) =>
        Ok(await cashBook.ListAsync(centerId, from, to));

    [HttpPost("finance/cashbook")]
    [RequirePermission(Permissions.FinanceEdit, Permissions.PosUse)]
    public async Task<ActionResult> CashBookAdd([FromBody] CashBookIn body)
    {
        if (!await User.CanAccessCenterAsync(db, UserId(), body.AccountingCenterId, Permissions.FinanceEdit))
            return Forbid();
        try
        {
            return Ok(await cashBook.AddAsync(body.AccountingCenterId, body.Kind, body.Amount, body.Description, UserId()));
        }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    // ── Settlements ──
    [HttpGet("finance/settlements")]
    [RequirePermission(Permissions.FinanceView, Permissions.PartnersView)]
    public async Task<ActionResult> Settlements([FromQuery] Guid? partnerId) =>
        Ok(await settlements.ListAsync(partnerId));

    [HttpPost("finance/settlements")]
    [RequirePermission(Permissions.FinanceEdit)]
    public async Task<ActionResult> SettlementAdd([FromBody] SettlementIn body)
    {
        try
        {
            return Ok(await settlements.CreateAsync(body.PartnerId, body.Amount, body.Kind, body.Comment, UserId()));
        }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    // ── Distribution ──
    [HttpPost("warehouse/distribute")]
    [RequirePermission(Permissions.DocumentsPost, Permissions.NetworkManage)]
    public async Task<ActionResult> Distribute([FromBody] DistributeRequest body)
    {
        try
        {
            return Ok(await distribution.DistributeAsync(body.SourceWarehouseId, body.Targets, UserId(), body.Comment));
        }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    // ── Wave 15: products CSV export (filtered) ──
    [HttpGet("products/export.csv")]
    [RequirePermission(Permissions.ProductsView)]
    public async Task<IActionResult> ExportProducts([FromQuery] string? q)
    {
        var query = db.Products.AsQueryable().Where(p => p.IsActive);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim();
            query = query.Where(p => p.Name.Contains(t) || (p.Barcode != null && p.Barcode.Contains(t)) || (p.Article != null && p.Article.Contains(t)));
        }
        var list = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
            query.OrderBy(p => p.Name).Take(10000));
        var sb = new StringBuilder();
        sb.AppendLine("Barcode;Article;Name;Unit;PurchasePrice;RetailPrice;WholesalePrice;RequiresSerial");
        foreach (var p in list)
            sb.AppendLine($"{CsvUtil.Escape(p.Barcode)};{CsvUtil.Escape(p.Article)};{CsvUtil.Escape(p.Name)};{CsvUtil.Escape(p.Unit)};{p.PurchasePrice};{p.RetailPrice};{p.WholesalePrice};{(p.RequiresSerial ? 1 : 0)}");
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8", $"products-{DateTime.UtcNow:yyyyMMdd}.csv");
    }
}
