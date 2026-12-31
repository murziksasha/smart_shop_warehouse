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

[ApiController]
[Authorize]
[Route("api")]
public class Wave4Controller(
    PeriodService periods,
    TemplateService templates,
    NotificationService notifications,
    InventoryOfflineService invOffline,
    DashboardService dashboard,
    PrintService print,
    AppDbContext db) : ControllerBase
{
    private Guid UserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }

    // —— Dashboard ——
    [HttpGet("dashboard")]
    [RequirePermission(Permissions.ReportsView, Permissions.SettingsManage, Permissions.DocumentsView)]
    public async Task<ActionResult> Dash([FromServices] IHttpClientFactory http, [FromServices] IConfiguration config)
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
        return Ok(await dashboard.SnapshotAsync());
    }

    // —— Periods ——
    [HttpGet("periods")]
    [RequirePermission(Permissions.SettingsManage, Permissions.ReportsView)]
    public async Task<ActionResult> PeriodList() => Ok(new
    {
        items = await periods.ListAsync(),
        lastClosedTo = await periods.GetLastClosedToAsync()
    });

    [HttpPost("periods/close")]
    [RequirePermission(Permissions.SettingsManage)]
    public async Task<ActionResult> PeriodClose([FromBody] CloseIn input)
    {
        try { return Ok(await periods.CloseAsync(input.PeriodTo, UserId(), input.Comment)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("periods/delete-stats")]
    [RequirePermission(Permissions.SettingsManage)]
    public async Task<ActionResult> DeleteStats([FromBody] DeleteStatsIn input)
    {
        try { return Ok(await periods.DeleteStatsAsync(input.Before, UserId(), input.KeepBalances)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    public record CloseIn(DateTime PeriodTo, string? Comment);
    public record DeleteStatsIn(DateTime Before, bool KeepBalances = true);

    // —— Templates ——
    [HttpGet("templates")]
    [RequirePermission(Permissions.SettingsManage, Permissions.PosUse)]
    public async Task<ActionResult> TplList([FromQuery] string? code) => Ok(await templates.ListAsync(code));

    [HttpPost("templates")]
    [RequirePermission(Permissions.SettingsManage)]
    public async Task<ActionResult> TplSave([FromBody] PrintTemplate tpl) => Ok(await templates.SaveAsync(tpl));

    [HttpPost("templates/preview/receipt/{documentId:guid}")]
    [RequirePermission(Permissions.SettingsManage, Permissions.DocumentsView, Permissions.PosUse)]
    public async Task<ActionResult> TplPreview(Guid documentId)
    {
        try
        {
            var text = await templates.RenderReceiptAsync(documentId, print);
            return Ok(new { text });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    // —— Notifications ——
    [HttpGet("notifications")]
    [RequirePermission(Permissions.PosUse, Permissions.DocumentsView, Permissions.WarehouseView, Permissions.ReportsView, Permissions.SettingsManage)]
    public async Task<ActionResult> NotifList() => Ok(await notifications.ListAsync());

    /// <summary>Wave 40: inbox page.</summary>
    [HttpGet("notifications/page")]
    [RequirePermission(Permissions.PosUse, Permissions.DocumentsView, Permissions.WarehouseView, Permissions.ReportsView, Permissions.SettingsManage)]
    public async Task<ActionResult> NotifPage(
        [FromQuery] bool? unreadOnly,
        [FromQuery] string? kind,
        [FromQuery] int skip = 0,
        [FromQuery] int take = 50)
        => Ok(await notifications.PageAsync(unreadOnly, kind, skip, take));

    [HttpPost("notifications/{id:guid}/read")]
    [RequirePermission(Permissions.PosUse, Permissions.DocumentsView, Permissions.WarehouseView, Permissions.ReportsView, Permissions.SettingsManage)]
    public async Task<ActionResult> NotifRead(Guid id)
    {
        await notifications.MarkReadAsync(id);
        return Ok(new { ok = true });
    }

    [HttpPost("notifications/read-all")]
    [RequirePermission(Permissions.PosUse, Permissions.DocumentsView, Permissions.WarehouseView, Permissions.ReportsView, Permissions.SettingsManage)]
    public async Task<ActionResult> NotifReadAll()
    {
        await notifications.MarkAllReadAsync();
        return Ok(new { ok = true });
    }

    [HttpDelete("notifications/{id:guid}")]
    [RequirePermission(Permissions.SettingsManage)]
    public async Task<ActionResult> NotifDelete(Guid id)
    {
        var ok = await notifications.DeleteAsync(id);
        return ok ? Ok(new { ok = true }) : NotFound();
    }

    // —— Inventory offline ——
    [HttpPost("inventory/offline-sync")]
    [RequirePermission(Permissions.DocumentsPost)]
    public async Task<ActionResult> InvSync([FromBody] InvSyncIn input)
    {
        return Ok(await invOffline.SyncAsync(input.ClientKey, input.WarehouseId, input.Lines, UserId()));
    }

    [HttpGet("inventory/offline-batches")]
    [RequirePermission(Permissions.DocumentsView, Permissions.DocumentsPost)]
    public async Task<ActionResult> InvBatches() => Ok(await invOffline.ListAsync());

    public record InvSyncIn(string ClientKey, Guid WarehouseId, List<InventoryLineDto> Lines);

    // —— Extended reports ——
    [HttpGet("reports/turnover")]
    [RequirePermission(Permissions.ReportsView)]
    public async Task<ActionResult> Turnover([FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var f = (from ?? DateTime.UtcNow.AddDays(-30)).Date;
        var t = (to ?? DateTime.UtcNow).Date.AddDays(1);
        var moveRows = await db.StockMovements.AsNoTracking()
            .Where(m => m.OccurredAt >= f && m.OccurredAt < t)
            .Select(m => new { m.ProductId, m.Kind, m.Quantity })
            .ToListAsync();
        var moves = moveRows
            .GroupBy(m => m.ProductId)
            .Select(g => new
            {
                productId = g.Key,
                inQty = g.Where(x => x.Kind == StockMovementKind.In).Sum(x => x.Quantity),
                outQty = g.Where(x => x.Kind == StockMovementKind.Out).Sum(x => x.Quantity)
            })
            .ToList();
        var names = await db.Products.ToDictionaryAsync(p => p.Id, p => p.Name);
        return Ok(moves.Select(m => new
        {
            m.productId,
            name = names.GetValueOrDefault(m.productId, "?"),
            m.inQty,
            m.outQty,
            net = m.inQty - m.outQty
        }).OrderByDescending(x => x.outQty).Take(100));
    }

    [HttpGet("reports/cash")]
    [RequirePermission(Permissions.ReportsView, Permissions.FinanceView)]
    public async Task<ActionResult> CashReport([FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var f = (from ?? DateTime.UtcNow.AddDays(-30)).Date;
        var t = (to ?? DateTime.UtcNow).Date.AddDays(1);
        var sales = await db.Documents
            .Where(d => d.Type == DocumentType.Sale && d.Status == DocumentStatus.Posted
                        && d.PostedAt >= f && d.PostedAt < t)
            .ToListAsync();
        return Ok(new
        {
            cash = sales.Sum(s => s.PaidCash),
            card = sales.Sum(s => s.PaidCard),
            bonus = sales.Sum(s => s.PaidBonus),
            gift = sales.Sum(s => s.PaidGiftCert),
            total = sales.Sum(s => s.TotalAmount),
            checks = sales.Count
        });
    }

    [HttpGet("reports/suppliers")]
    [RequirePermission(Permissions.ReportsView)]
    public async Task<ActionResult> Suppliers([FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var f = (from ?? DateTime.UtcNow.AddDays(-90)).Date;
        var t = (to ?? DateTime.UtcNow).Date.AddDays(1);
        var receiptDocs = await db.Documents.AsNoTracking()
            .Where(d => d.Type == DocumentType.Receipt && d.Status == DocumentStatus.Posted
                        && d.PostedAt >= f && d.PostedAt < t && d.PartnerId != null)
            .Select(d => new { d.PartnerId, Name = d.Partner!.Name, d.TotalAmount })
            .ToListAsync();
        var rows = receiptDocs
            .GroupBy(d => new { d.PartnerId, d.Name })
            .Select(g => new { g.Key.PartnerId, g.Key.Name, docs = g.Count(), sum = g.Sum(x => x.TotalAmount) })
            .OrderByDescending(x => x.sum)
            .Take(50)
            .ToList();
        return Ok(rows);
    }

    [HttpGet("reports/inventory-value")]
    [RequirePermission(Permissions.ReportsView)]
    public async Task<ActionResult> InvValue()
    {
        var rows = await (
            from b in db.StockBalances
            join p in db.Products on b.ProductId equals p.Id
            join w in db.Warehouses on b.WarehouseId equals w.Id
            where b.Quantity != 0
            select new
            {
                warehouse = w.Name,
                product = p.Name,
                b.Quantity,
                b.AvgPurchasePrice,
                value = b.Quantity * b.AvgPurchasePrice,
                retailValue = b.Quantity * p.RetailPrice
            }).OrderByDescending(x => x.value).Take(200).ToListAsync();
        return Ok(new
        {
            totalCost = rows.Sum(r => r.value),
            totalRetail = rows.Sum(r => r.retailValue),
            rows
        });
    }

    // —— Company ——
    [HttpGet("company")]
    [RequirePermission(Permissions.SettingsManage, Permissions.ReportsView, Permissions.DocumentsView)]
    public async Task<ActionResult> CompanyGet() => Ok(await db.Companies.FirstAsync());

    [HttpPut("company")]
    [RequirePermission(Permissions.SettingsManage)]
    public async Task<ActionResult> CompanySave([FromBody] Company input)
    {
        var c = await db.Companies.FirstAsync();
        c.Name = input.Name;
        c.LegalName = input.LegalName;
        c.TaxId = input.TaxId;
        c.CurrencyCode = input.CurrencyCode;
        c.CurrencySymbol = input.CurrencySymbol;
        await db.SaveChangesAsync();
        return Ok(c);
    }

    // —— Search (command palette) ——
    [HttpGet("search")]
    [RequirePermission(Permissions.ProductsView, Permissions.DocumentsView, Permissions.PartnersView, Permissions.PosUse)]
    public async Task<ActionResult> Search([FromQuery] string q, [FromQuery] int take = 20)
    {
        if (string.IsNullOrWhiteSpace(q)) return Ok(Array.Empty<object>());
        var term = q.Trim();
        take = Math.Clamp(take, 1, 40);

        var canProducts = User.HasPermission(Permissions.ProductsView) || User.HasPermission(Permissions.PosUse);
        var canPartners = User.HasPermission(Permissions.PartnersView) || User.HasPermission(Permissions.PosUse);
        var canDocs = User.HasPermission(Permissions.DocumentsView) || User.HasPermission(Permissions.PosUse);

        var exactBarcode = canProducts
            ? await db.Products.AsNoTracking()
                .Where(p => p.IsActive && p.Barcode == term)
                .Select(p => new { type = "product", p.Id, title = p.Name, subtitle = p.Barcode, score = 0 })
                .ToListAsync()
            : [];
        var exactArticle = canProducts
            ? await db.Products.AsNoTracking()
                .Where(p => p.IsActive && p.Article == term)
                .Select(p => new { type = "product", p.Id, title = p.Name, subtitle = p.Article, score = 1 })
                .ToListAsync()
            : [];
        var products = canProducts
            ? await db.Products.AsNoTracking()
                .Where(p => p.IsActive &&
                    (p.Name.Contains(term) || (p.Barcode != null && p.Barcode.Contains(term)) ||
                     (p.Article != null && p.Article.Contains(term))))
                .OrderBy(p => p.Name)
                .Take(take)
                .Select(p => new { type = "product", p.Id, title = p.Name, subtitle = p.Barcode, score = 2 })
                .ToListAsync()
            : [];

        var partners = canPartners
            ? await db.Partners.AsNoTracking()
                .Where(p => p.IsActive &&
                    (p.Name.Contains(term) || (p.Phone != null && p.Phone.Contains(term)) ||
                     (p.DiscountCardCode != null && p.DiscountCardCode == term)))
                .Take(take)
                .Select(p => new { type = "partner", p.Id, title = p.Name, subtitle = p.Phone, score = 2 })
                .ToListAsync()
            : [];
        var docs = canDocs
            ? await db.Documents.AsNoTracking()
                .Where(d => d.Number.Contains(term) ||
                            (d.FiscalFiscalNumber != null && d.FiscalFiscalNumber.Contains(term)))
                .OrderByDescending(d => d.DocumentDate)
                .Take(take)
                .Select(d => new { type = "document", d.Id, title = d.Number, subtitle = d.Type.ToString(), score = 2 })
                .ToListAsync()
            : [];

        var seen = new HashSet<Guid>();
        var merged = new List<object>();
        foreach (var p in exactBarcode.Concat(exactArticle).Concat(products).OrderBy(x => x.score))
        {
            if (!seen.Add(p.Id)) continue;
            merged.Add(new { p.type, p.Id, p.title, p.subtitle });
            if (merged.Count >= take) break;
        }
        foreach (var p in partners)
        {
            merged.Add(new { p.type, p.Id, p.title, p.subtitle });
            if (merged.Count >= take * 2) break;
        }
        foreach (var d in docs)
        {
            merged.Add(new { d.type, d.Id, d.title, d.subtitle });
            if (merged.Count >= take * 3) break;
        }
        return Ok(merged);
    }
}
