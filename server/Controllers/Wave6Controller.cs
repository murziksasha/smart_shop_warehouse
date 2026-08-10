using System.Globalization;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Server.Hubs;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record BulkRepriceItem(Guid ProductId, decimal? RetailPrice, decimal? PurchasePrice, decimal? WholesalePrice);
public record BulkRepriceRequest(List<BulkRepriceItem> Items, decimal? PercentMarkup = null, bool ApplyToSelectedOnly = true);
public record GenerateBarcodeRequest(string? Prefix);

[ApiController]
[Authorize]
[Route("api")]
public class Wave6Controller(
    AppDbContext db,
    AuditService audit,
    IRealtimeNotifier realtime,
    NotificationService notifications,
    PriceHistoryService priceHistory) : ControllerBase
{
    private Guid UserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }

    /// <summary>Масова переоцінка цін у картках (без складського протоколу переоцінки).</summary>
    [HttpPost("products/bulk-reprice")]
    [RequirePermission(Permissions.ProductsEdit)]
    public async Task<ActionResult> BulkReprice([FromBody] BulkRepriceRequest request)
    {
        if (request.Items is null || request.Items.Count == 0)
            return BadRequest(new { message = "Порожній список товарів" });

        var ids = request.Items.Select(i => i.ProductId).ToList();
        var products = await db.Products.Where(p => ids.Contains(p.Id)).ToListAsync();
        var map = request.Items.ToDictionary(i => i.ProductId);
        var updated = 0;

        foreach (var p in products)
        {
            if (!map.TryGetValue(p.Id, out var item)) continue;

            var oldP = p.PurchasePrice;
            var oldR = p.RetailPrice;
            var oldW = p.WholesalePrice;

            if (request.PercentMarkup is { } pct && pct != 0)
            {
                p.RetailPrice = Math.Round(p.RetailPrice * (1 + pct / 100m), 2);
            }
            else
            {
                if (item.RetailPrice is { } r) p.RetailPrice = r;
                if (item.PurchasePrice is { } c) p.PurchasePrice = c;
                if (item.WholesalePrice is { } w) p.WholesalePrice = w;
            }

            p.UpdatedAt = DateTime.UtcNow;
            priceHistory.Track(p, oldP, oldR, oldW, "bulk", UserId());
            updated++;
        }

        await db.SaveChangesAsync();
        await audit.LogAsync(UserId(), "bulk_reprice", "Product", null, $"count={updated}");
        await realtime.NotifyToastAsync("Переоцінка", $"Оновлено цін: {updated}", "/products");
        // notify clients to refresh product grids
        foreach (var id in request.Items.Select(i => i.ProductId).Distinct().Take(50))
            await realtime.NotifyProductChangedAsync(id, "bulk_reprice");
        return Ok(new { updated });
    }

    [HttpPost("products/generate-barcode")]
    [RequirePermission(Permissions.ProductsEdit)]
    public ActionResult GenerateBarcode([FromBody] GenerateBarcodeRequest? body)
    {
        var code = BarcodeUtil.GenerateEan13(body?.Prefix ?? "200");
        return Ok(new { barcode = code, valid = BarcodeUtil.ValidateEan13(code) });
    }

    [HttpGet("products/validate-barcode/{code}")]
    [RequirePermission(Permissions.ProductsView)]
    public ActionResult ValidateBarcode(string code) =>
        Ok(new { barcode = code, valid = BarcodeUtil.ValidateEan13(code) });

    /// <summary>Експорт журналу аудиту у CSV.</summary>
    [HttpGet("audit/export")]
    [RequirePermission(Permissions.SettingsManage)]
    public async Task<IActionResult> ExportAudit([FromQuery] int take = 5000)
    {
        var rows = await db.AuditLogs
            .OrderByDescending(a => a.CreatedAt)
            .Take(Math.Clamp(take, 1, 50000))
            .ToListAsync();

        var sb = new StringBuilder();
        sb.AppendLine("CreatedAt;UserId;Action;EntityType;EntityId;Details");
        foreach (var a in rows)
        {
            sb.Append(a.CreatedAt.ToString("o", CultureInfo.InvariantCulture)).Append(';')
                .Append(a.UserId).Append(';')
                .Append(Escape(a.Action)).Append(';')
                .Append(Escape(a.EntityType)).Append(';')
                .Append(Escape(a.EntityId)).Append(';')
                .Append(Escape(a.Details)).AppendLine();
        }

        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8", $"audit-{DateTime.UtcNow:yyyyMMdd-HHmm}.csv");
    }

    /// <summary>Швидка статистика для баннера сповіщень.</summary>
    [HttpGet("notifications/summary")]
    public async Task<ActionResult> NotifSummary()
    {
        await notifications.RefreshLowStockAsync();
        var unread = await db.Notifications.CountAsync(n => !n.IsRead);
        var latest = await db.Notifications
            .OrderByDescending(n => n.CreatedAt)
            .Take(8)
            .Select(n => new { n.Id, n.Kind, n.Title, n.Body, n.Link, n.IsRead, n.CreatedAt })
            .ToListAsync();
        return Ok(new { unread, latest });
    }

    /// <summary>Звіт дебіторки / кредиторки: незакриті рахунки + неоплачені приходи.</summary>
    [HttpGet("reports/partner-balances")]
    [RequirePermission(Permissions.FinanceView)]
    public async Task<ActionResult> PartnerBalances([FromQuery] string? kind)
    {
        var partners = await db.Partners.Where(p => p.IsActive).ToListAsync();
        if (string.Equals(kind, "customer", StringComparison.OrdinalIgnoreCase))
            partners = partners.Where(p => p.Kind is PartnerKind.Customer or PartnerKind.Both).ToList();
        else if (string.Equals(kind, "supplier", StringComparison.OrdinalIgnoreCase))
            partners = partners.Where(p => p.Kind is PartnerKind.Supplier or PartnerKind.Both).ToList();

        var docs = await db.Documents
            .Where(d => d.Status == DocumentStatus.Posted && d.PartnerId != null)
            .Select(d => new
            {
                d.PartnerId,
                d.Type,
                d.TotalAmount,
                d.PaidCash,
                d.PaidCard,
                d.PaidBonus,
                d.PaidGiftCert,
                d.InvoiceStage
            })
            .ToListAsync();

        var items = partners.Select(p =>
        {
            var pd = docs.Where(d => d.PartnerId == p.Id).ToList();
            // клієнт винен: рахунки не Paid
            var receivable = pd
                .Where(d => d.Type == DocumentType.Invoice && d.InvoiceStage != InvoiceStage.Paid && d.InvoiceStage != InvoiceStage.Cancelled)
                .Sum(d => Math.Max(0, d.TotalAmount - (d.PaidCash + d.PaidCard + d.PaidBonus + d.PaidGiftCert)));
            // ми винні постачальнику: приходи без повної оплати (paid fields)
            var payable = pd
                .Where(d => d.Type == DocumentType.Receipt)
                .Sum(d => Math.Max(0, d.TotalAmount - (d.PaidCash + d.PaidCard)));
            return new
            {
                p.Id,
                p.Name,
                p.Kind,
                p.Phone,
                p.DiscountPercent,
                p.BonusBalance,
                receivable,
                payable,
                balance = receivable - payable
            };
        })
        .Where(x => x.receivable != 0 || x.payable != 0)
        .OrderByDescending(x => Math.Abs(x.balance))
        .Take(500)
        .ToList();

        return Ok(new
        {
            receivables = items.Sum(x => x.receivable),
            payables = items.Sum(x => x.payable),
            items
        });
    }

    /// <summary>Топ товарів за продажами (кількість) за період.</summary>
    [HttpGet("reports/top-products")]
    [RequirePermission(Permissions.ReportsView)]
    public async Task<ActionResult> TopProducts([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int take = 20)
    {
        var f = (from ?? DateTime.UtcNow.AddDays(-30)).Date;
        var t = (to ?? DateTime.UtcNow).Date.AddDays(1);
        var sales = await db.Documents
            .Where(d => d.Type == DocumentType.Sale && d.Status == DocumentStatus.Posted
                        && d.PostedAt >= f && d.PostedAt < t)
            .SelectMany(d => d.Lines)
            .GroupBy(l => l.ProductId)
            .Select(g => new
            {
                ProductId = g.Key,
                Qty = g.Sum(x => x.Quantity),
                Amount = g.Sum(x => x.Quantity * x.Price * (1 - x.DiscountPercent / 100m))
            })
            .OrderByDescending(x => x.Amount)
            .Take(Math.Clamp(take, 1, 100))
            .ToListAsync();

        var productIds = sales.Select(s => s.ProductId).ToList();
        var names = await db.Products.Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Name);

        return Ok(sales.Select(s => new
        {
            s.ProductId,
            name = names.GetValueOrDefault(s.ProductId, "?"),
            s.Qty,
            s.Amount
        }));
    }

    /// <summary>Пінг realtime (для перевірки SignalR з API).</summary>
    [HttpPost("realtime/ping")]
    public async Task<ActionResult> RealtimePing()
    {
        await realtime.NotifyToastAsync("Система", "Realtime OK (хвиля 6)", "/");
        return Ok(new { ok = true, wave = 6 });
    }

    private static string Escape(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }
}
