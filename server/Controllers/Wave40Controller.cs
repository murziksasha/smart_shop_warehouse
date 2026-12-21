using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

/// <summary>Wave 40: inbox helpers, inventory queue health, label caps.</summary>
[ApiController]
[Authorize]
[Route("api")]
public class Wave40Controller(AppDbContext db, NotificationService notifications) : ControllerBase
{
    private Guid UserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }

    /// <summary>Refresh actionable + low stock then return page.</summary>
    [HttpPost("notifications/refresh")]
    [RequirePermission(Permissions.ReportsView, Permissions.SettingsManage, Permissions.DocumentsView)]
    public async Task<ActionResult> RefreshAndList(
        [FromServices] IHttpClientFactory http,
        [FromServices] IConfiguration config)
    {
        await notifications.RefreshLowStockAsync();
        var agentOnline = false;
        try
        {
            var client = http.CreateClient("agent");
            client.Timeout = TimeSpan.FromSeconds(1);
            var url = (config["HardwareAgent:Url"] ?? "http://127.0.0.1:5088").TrimEnd('/') + "/health";
            agentOnline = (await client.GetAsync(url)).IsSuccessStatusCode;
        }
        catch { /* offline */ }
        await notifications.RefreshActionableAsync(agentOnline);
        return Ok(await notifications.PageAsync(null, null, 0, 30));
    }

    [HttpGet("inventory/offline-queue-stats")]
    [RequirePermission(Permissions.DocumentsPost, Permissions.DocumentsView)]
    public async Task<ActionResult> InvQueueStats()
    {
        var pending = await db.InventoryOfflineBatches.CountAsync(b => b.Status == "pending");
        var failed = await db.InventoryOfflineBatches.CountAsync(b => b.Status == "failed");
        var posted = await db.InventoryOfflineBatches.CountAsync(b => b.Status == "posted");
        var recent = await db.InventoryOfflineBatches.AsNoTracking()
            .OrderByDescending(b => b.CreatedAt)
            .Take(10)
            .Select(b => new
            {
                b.Id,
                b.ClientKey,
                b.Status,
                b.WarehouseId,
                b.ResultDocumentId,
                b.Error,
                b.CreatedAt,
                b.ProcessedAt
            })
            .ToListAsync();
        return Ok(new { pending, failed, posted, recent });
    }

    [HttpGet("documents/{id:guid}/summary")]
    [RequirePermission(Permissions.DocumentsView, Permissions.PosUse)]
    public async Task<ActionResult> DocumentSummary(Guid id, [FromServices] DocumentService documents)
    {
        var doc = await documents.GetAsync(id);
        if (doc is null) return NotFound();
        return Ok(new
        {
            doc.Id,
            doc.Number,
            doc.Type,
            doc.Status,
            doc.DocumentDate,
            doc.PostedAt,
            doc.TotalAmount,
            doc.PartnerName,
            doc.WarehouseName,
            doc.TargetWarehouseName,
            doc.Comment,
            doc.FiscalStatus,
            doc.FiscalFiscalNumber,
            lineCount = doc.Lines.Count,
            lines = doc.Lines.Select(l => new
            {
                l.ProductId,
                l.ProductName,
                l.Barcode,
                l.Quantity,
                l.Price,
                l.DiscountPercent,
                l.Amount
            })
        });
    }

    /// <summary>Wave 41: day checklist for DayWizard / shift close polish.</summary>
    [HttpGet("ops/day-checklist")]
    [RequirePermission(Permissions.PosUse, Permissions.ReportsView, Permissions.DocumentsView)]
    public async Task<ActionResult> DayChecklist()
    {
        var today = DateTime.UtcNow.Date;
        var next = today.AddDays(1);
        var openShifts = await db.CashShifts.AsNoTracking()
            .Where(s => s.IsOpen)
            .Select(s => new
            {
                s.Id,
                s.AccountingCenterId,
                s.OpenedAt,
                s.OpeningCash,
                openedBy = s.OpenedByUserId
            })
            .ToListAsync();

        var sales = await db.Documents.AsNoTracking()
            .Where(d => d.Type == SoftForTorg.Shared.DocumentType.Sale
                        && d.Status == SoftForTorg.Shared.DocumentStatus.Posted
                        && d.PostedAt >= today && d.PostedAt < next)
            .ToListAsync();

        var returns = await db.Documents.AsNoTracking()
            .CountAsync(d => d.Type == SoftForTorg.Shared.DocumentType.CustomerReturn
                             && d.Status == SoftForTorg.Shared.DocumentStatus.Posted
                             && d.PostedAt >= today && d.PostedAt < next);

        var drafts = await db.Documents.CountAsync(d => d.Status == SoftForTorg.Shared.DocumentStatus.Draft);
        var failedFiscal = await db.Documents.CountAsync(d =>
            d.Type == SoftForTorg.Shared.DocumentType.Sale
            && d.Status == SoftForTorg.Shared.DocumentStatus.Posted
            && d.FiscalStatus == SoftForTorg.Shared.FiscalStatus.Failed
            && d.PostedAt >= today && d.PostedAt < next);

        var closedToday = await db.CashShifts.CountAsync(s =>
            !s.IsOpen && s.ClosedAt != null && s.ClosedAt >= today && s.ClosedAt < next);

        return Ok(new
        {
            day = today,
            openShiftsCount = openShifts.Count,
            openShifts,
            salesCount = sales.Count,
            salesSum = sales.Sum(s => s.TotalAmount),
            cash = sales.Sum(s => s.PaidCash),
            card = sales.Sum(s => s.PaidCard),
            returnsCount = returns,
            draftDocuments = drafts,
            failedFiscal,
            closedShiftsToday = closedToday,
            suggested = new
            {
                openShiftDone = openShifts.Count > 0 || sales.Count > 0 || closedToday > 0,
                salesDone = sales.Count > 0,
                closeDone = closedToday > 0 && openShifts.Count == 0,
                needsClose = openShifts.Count > 0,
                needsFiscalCheck = failedFiscal > 0
            },
            utc = DateTime.UtcNow
        });
    }
}
