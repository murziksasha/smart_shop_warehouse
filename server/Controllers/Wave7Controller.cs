using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record AutoBackupConfigRequest(bool Enabled, int HourUtc, int KeepDays);
public record SupplierOrderRequest(
    Guid WarehouseId,
    Guid? PartnerId,
    string? Comment,
    List<DocumentLineInput> Lines);

[ApiController]
[Authorize]
[Route("api")]
public class Wave7Controller(
    AppDbContext db,
    PriceHistoryService prices,
    DocumentService documents,
    BackupService backups,
    AuditService audit,
    IConfiguration config) : ControllerBase
{
    private Guid UserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }

    // —— Price history ——
    [HttpGet("products/{id:guid}/price-history")]
    [RequirePermission(Permissions.ProductsView)]
    public async Task<ActionResult> ProductPriceHistory(Guid id, [FromQuery] int take = 50) =>
        Ok(await prices.ListAsync(id, take));

    [HttpGet("price-history")]
    [RequirePermission(Permissions.ProductsView, Permissions.ReportsView)]
    public async Task<ActionResult> AllPriceHistory([FromQuery] int take = 100) =>
        Ok(await prices.ListAsync(null, take));

    // —— Auto backup ——
    [HttpGet("backup/auto")]
    [RequirePermission(Permissions.BackupManage)]
    public async Task<ActionResult> GetAutoBackup() =>
        Ok(await AutoBackupHostedService.GetConfigAsync(db));

    [HttpPut("backup/auto")]
    [RequirePermission(Permissions.BackupManage)]
    public async Task<ActionResult> SaveAutoBackup([FromBody] AutoBackupConfigRequest body)
    {
        await AutoBackupHostedService.SaveConfigAsync(db, body.Enabled, body.HourUtc, body.KeepDays);
        await audit.LogAsync(UserId(), "backup_auto_config", "AppSetting", null,
            $"enabled={body.Enabled};hour={body.HourUtc};keep={body.KeepDays}");
        return Ok(await AutoBackupHostedService.GetConfigAsync(db));
    }

    [HttpPost("backup/prune")]
    [RequirePermission(Permissions.BackupManage)]
    public ActionResult PruneBackups([FromQuery] int keepDays = 14)
    {
        var n = backups.PruneOlderThan(TimeSpan.FromDays(Math.Clamp(keepDays, 1, 365)));
        return Ok(new { removed = n });
    }

    // —— Supplier order (чернетка приходу як замовлення) ——
    [HttpPost("supplier-orders")]
    [RequirePermission(Permissions.DocumentsPost)]
    public async Task<ActionResult> CreateSupplierOrder([FromBody] SupplierOrderRequest request)
    {
        if (request.Lines is null || request.Lines.Count == 0)
            return BadRequest(new { message = "Додайте рядки замовлення" });

        try
        {
            var doc = await documents.CreateAsync(new CreateDocumentRequest(
                DocumentType.Receipt,
                request.WarehouseId,
                request.PartnerId,
                null,
                null,
                null,
                $"[Замовлення постачальнику] {request.Comment}".Trim(),
                request.Lines,
                PostImmediately: false
            ), UserId());

            await audit.LogAsync(UserId(), "supplier_order", "Document", doc.Id.ToString(), doc.Number);
            return Ok(new { doc.Id, doc.Number, doc.Status, message = "Чернетка приходу (замовлення) створена" });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("supplier-orders")]
    [RequirePermission(Permissions.DocumentsView)]
    public async Task<ActionResult> ListSupplierOrders([FromQuery] int take = 50)
    {
        var items = await db.Documents.AsNoTracking()
            .Where(d => d.Type == DocumentType.Receipt && d.Comment != null && d.Comment.Contains("[Замовлення постачальнику]"))
            .OrderByDescending(d => d.DocumentDate)
            .Take(take)
            .Select(d => new
            {
                d.Id,
                d.Number,
                d.Status,
                d.DocumentDate,
                d.TotalAmount,
                d.PartnerId,
                partnerName = d.Partner != null ? d.Partner.Name : null,
                d.Comment
            })
            .ToListAsync();
        return Ok(items);
    }

    // —— Day close summary (Z-like managerial) ——
    [HttpGet("reports/day-close")]
    [RequirePermission(Permissions.ReportsView, Permissions.PosUse)]
    public async Task<ActionResult> DayClose([FromQuery] DateTime? day)
    {
        var d = (day ?? DateTime.UtcNow).Date;
        var next = d.AddDays(1);
        var sales = await db.Documents.AsNoTracking()
            .Where(x => x.Type == DocumentType.Sale && x.Status == DocumentStatus.Posted
                        && x.PostedAt >= d && x.PostedAt < next)
            .ToListAsync();
        var returns = await db.Documents.AsNoTracking()
            .Where(x => x.Type == DocumentType.CustomerReturn && x.Status == DocumentStatus.Posted
                        && x.PostedAt >= d && x.PostedAt < next)
            .ToListAsync();
        var shifts = await db.CashShifts.AsNoTracking()
            .Where(s => s.OpenedAt >= d && s.OpenedAt < next)
            .ToListAsync();

        return Ok(new
        {
            day = d,
            salesCount = sales.Count,
            salesSum = sales.Sum(s => s.TotalAmount),
            cash = sales.Sum(s => s.PaidCash),
            card = sales.Sum(s => s.PaidCard),
            bonus = sales.Sum(s => s.PaidBonus),
            gift = sales.Sum(s => s.PaidGiftCert),
            returnsCount = returns.Count,
            returnsSum = returns.Sum(r => r.TotalAmount),
            openShifts = shifts.Count(s => s.IsOpen),
            closedShifts = shifts.Count(s => !s.IsOpen)
        });
    }

    // —— System status for settings ——
    [HttpGet("system/status")]
    public async Task<ActionResult> SystemStatus()
    {
        var productCount = await db.Products.CountAsync(p => p.IsActive);
        var partnerCount = await db.Partners.CountAsync(p => p.IsActive);
        var docCount = await db.Documents.CountAsync();
        var schema = await db.SchemaMeta.AsNoTracking().FirstOrDefaultAsync(s => s.Key == "version");
        return Ok(new
        {
            version = HealthController.AppVersion,
            wave = 16,
            schemaVersion = schema?.Value ?? "?",
            provider = config["Database:Provider"] ?? "Sqlite",
            productCount,
            partnerCount,
            docCount,
            utc = DateTime.UtcNow
        });
    }

    // —— Smoke self-check (auth required) ——
    [HttpGet("system/smoke")]
    [RequirePermission(Permissions.SettingsManage)]
    public async Task<ActionResult> Smoke()
    {
        var checks = new List<(string name, bool ok, string? detail)>
        {
            ("db", await db.Database.CanConnectAsync(), null),
            ("products", await db.Products.AnyAsync(), "at least one product recommended"),
            ("warehouses", await db.Warehouses.AnyAsync(), null),
            ("users", await db.Users.AnyAsync(), null),
            ("roles", await db.Roles.AnyAsync(), null),
            ("prro_settings", await db.PrroSettings.AnyAsync(), null),
            ("integration_settings", await db.IntegrationSettings.AnyAsync(), null),
            ("templates", await db.PrintTemplates.AnyAsync(), null),
        };

        var allOk = checks.All(c => c.ok);
        return Ok(new
        {
            ok = allOk,
            checks = checks.Select(c => new { c.name, c.ok, c.detail }),
            version = HealthController.AppVersion
        });
    }
}
