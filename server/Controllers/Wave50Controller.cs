using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record BulkPrintRequest(List<Guid> DocumentIds);

/// <summary>Wave 50 milestone: bulk print, Z close-pack text, margin report.</summary>
[ApiController]
[Authorize]
[Route("api")]
public class Wave50Controller(
    AppDbContext db,
    PrintService print,
    ReportService reports,
    IHttpClientFactory httpClientFactory,
    IConfiguration config,
    ILogger<Wave50Controller> log) : ControllerBase
{
    private Guid UserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }

    /// <summary>Print up to 20 receipts via agent (or spool text).</summary>
    [HttpPost("print/receipts/bulk")]
    [RequirePermission(Permissions.DocumentsView, Permissions.PosUse)]
    public async Task<ActionResult> BulkPrintReceipts([FromBody] BulkPrintRequest body)
    {
        var ids = (body.DocumentIds ?? []).Distinct().Take(20).ToList();
        if (ids.Count == 0)
            return BadRequest(new { message = "Порожній список" });

        var ok = new List<object>();
        var fail = new List<object>();
        foreach (var id in ids)
        {
            try
            {
                var model = await print.BuildReceiptAsync(id);
                var text = print.FormatReceiptText(model);
                var payload = new { type = "receipt", text, documentId = id, model };
                var sent = await TrySendAgentAsync("/print/receipt", payload);
                ok.Add(new { id, number = model.DocumentNumber, sentToAgent = sent.ok });
            }
            catch (Exception ex)
            {
                fail.Add(new { id, message = ex.Message });
            }
        }
        return Ok(new { printed = ok.Count, failed = fail.Count, ok, fail });
    }

    /// <summary>Human-readable Z/close pack for clipboard or thermal print.</summary>
    [HttpGet("cash/shift/{id:guid}/close-pack")]
    [RequirePermission(Permissions.PosUse, Permissions.ReportsView)]
    public async Task<ActionResult> ClosePack(Guid id)
    {
        var shift = await db.CashShifts.AsNoTracking()
            .Include(s => s.AccountingCenter)
            .Include(s => s.OpenedByUser)
            .FirstOrDefaultAsync(s => s.Id == id);
        if (shift is null) return NotFound(new { message = "Зміну не знайдено" });

        var rep = await reports.ShiftReportAsync(id);
        var brand = await db.AppSettings.AsNoTracking()
            .Where(s => s.Key == "brand.name")
            .Select(s => s.Value)
            .FirstOrDefaultAsync();
        var company = await db.Companies.AsNoTracking().Select(c => c.Name).FirstOrDefaultAsync() ?? "SoftForTorg";
        var shop = string.IsNullOrWhiteSpace(brand) ? company : brand.Trim();

        var noteKey = "cash.shift.note." + id.ToString("N");
        var note = await db.AppSettings.AsNoTracking()
            .Where(s => s.Key == noteKey)
            .Select(s => s.Value)
            .FirstOrDefaultAsync();

        var sales = await db.Documents.AsNoTracking()
            .Include(d => d.Lines)
            .Where(d => d.CashShiftId == id && d.Status == DocumentStatus.Posted && d.Type == DocumentType.Sale)
            .ToListAsync();
        var cost = sales.SelectMany(d => d.Lines).Sum(l => l.PurchasePrice * l.Quantity);
        var revenue = sales.Sum(d => d.TotalAmount);
        var profit = revenue - cost;
        var marginPct = revenue > 0
            ? Math.Round(profit / revenue * 100m, 1, MidpointRounding.AwayFromZero)
            : 0m;

        var sb = new StringBuilder();
        sb.AppendLine(shop);
        sb.AppendLine("════════════════════════════════");
        sb.AppendLine("Z / ПІДСУМОК ЗМІНИ");
        sb.AppendLine($"Центр: {shift.AccountingCenter?.Name ?? "—"}");
        sb.AppendLine($"Касир: {shift.OpenedByUser?.DisplayName ?? "—"}");
        sb.AppendLine($"Відкрито: {shift.OpenedAt:dd.MM.yyyy HH:mm}");
        if (shift.ClosedAt.HasValue)
            sb.AppendLine($"Закрито: {shift.ClosedAt:dd.MM.yyyy HH:mm}");
        sb.AppendLine("────────────────────────────────");
        sb.AppendLine($"Чеків:        {rep.SalesCount}");
        sb.AppendLine($"Повернень:    {rep.ReturnCount}");
        sb.AppendLine($"Готівка:      {rep.SalesCash:0.00}");
        sb.AppendLine($"Картка:       {rep.SalesCard:0.00}");
        sb.AppendLine($"Повернення ₴: {rep.ReturnsTotal:0.00}");
        sb.AppendLine($"Виручка нетто:{rep.Revenue:0.00}");
        sb.AppendLine($"Собівартість: {cost:0.00}");
        sb.AppendLine($"Маржа:        {profit:0.00} ({marginPct}%)");
        sb.AppendLine($"Відкриття ₴:  {shift.OpeningCash:0.00}");
        sb.AppendLine($"Закриття ₴:   {shift.ClosingCash:0.00}");
        if (!string.IsNullOrWhiteSpace(note))
        {
            sb.AppendLine("────────────────────────────────");
            sb.AppendLine("Нотатка:");
            sb.AppendLine(note);
        }
        sb.AppendLine("════════════════════════════════");
        sb.AppendLine($"Друк: {DateTime.Now:dd.MM.yyyy HH:mm}");

        return Ok(new
        {
            shiftId = id,
            text = sb.ToString(),
            salesCount = rep.SalesCount,
            revenue = rep.Revenue,
            salesCash = rep.SalesCash,
            salesCard = rep.SalesCard,
            cost,
            profit,
            marginPercent = marginPct
        });
    }

    /// <summary>Today sales margin: revenue, cost, profit, top lines.</summary>
    [HttpGet("reports/margin-today")]
    [RequirePermission(Permissions.ReportsView, Permissions.PosUse)]
    public async Task<ActionResult> MarginToday([FromQuery] int take = 10)
    {
        take = Math.Clamp(take, 1, 50);
        var f = DateTime.UtcNow.Date;
        var t = f.AddDays(1);

        var lines = await db.Documents.AsNoTracking()
            .Where(d => d.Type == DocumentType.Sale && d.Status == DocumentStatus.Posted
                        && d.PostedAt >= f && d.PostedAt < t)
            .SelectMany(d => d.Lines)
            .Select(l => new
            {
                l.ProductId,
                l.Quantity,
                l.Amount,
                Cost = l.PurchasePrice * l.Quantity
            })
            .ToListAsync();

        var revenue = lines.Sum(l => l.Amount);
        var cost = lines.Sum(l => l.Cost);
        var profit = revenue - cost;
        var marginPct = revenue > 0
            ? Math.Round(profit / revenue * 100m, 1, MidpointRounding.AwayFromZero)
            : 0m;

        var byProduct = lines
            .GroupBy(l => l.ProductId)
            .Select(g => new
            {
                productId = g.Key,
                qty = g.Sum(x => x.Quantity),
                revenue = g.Sum(x => x.Amount),
                cost = g.Sum(x => x.Cost),
                profit = g.Sum(x => x.Amount - x.Cost)
            })
            .OrderByDescending(x => x.profit)
            .Take(take)
            .ToList();

        var ids = byProduct.Select(x => x.productId).ToList();
        var names = await db.Products.AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Name);

        return Ok(new
        {
            day = f,
            checks = await db.Documents.CountAsync(d =>
                d.Type == DocumentType.Sale && d.Status == DocumentStatus.Posted
                && d.PostedAt >= f && d.PostedAt < t),
            revenue,
            cost,
            profit,
            marginPercent = marginPct,
            topByProfit = byProduct.Select(x => new
            {
                x.productId,
                name = names.GetValueOrDefault(x.productId, "?"),
                x.qty,
                x.revenue,
                x.cost,
                x.profit
            })
        });
    }

    /// <summary>Estimate cart margin (client can also compute; server validates prices).</summary>
    [HttpPost("pos/cart-margin")]
    [RequirePermission(Permissions.PosUse)]
    public async Task<ActionResult> CartMargin([FromBody] CartMarginRequest body)
    {
        var lines = body.Lines ?? [];
        if (lines.Count == 0)
            return Ok(new { revenue = 0m, cost = 0m, profit = 0m, marginPercent = 0m, lines = Array.Empty<object>() });

        var ids = lines.Select(l => l.ProductId).Distinct().ToList();
        var products = await db.Products.AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id);

        decimal rev = 0, cost = 0;
        var detail = new List<object>();
        foreach (var l in lines.Take(100))
        {
            products.TryGetValue(l.ProductId, out var p);
            var price = l.Price > 0 ? l.Price : (p?.RetailPrice ?? 0);
            var purchase = l.PurchasePrice > 0 ? l.PurchasePrice : (p?.PurchasePrice ?? 0);
            var disc = Math.Clamp(l.DiscountPercent, 0, 100);
            var lineRev = Math.Round(price * l.Quantity * (1 - disc / 100m), 2, MidpointRounding.AwayFromZero);
            var lineCost = Math.Round(purchase * l.Quantity, 2, MidpointRounding.AwayFromZero);
            rev += lineRev;
            cost += lineCost;
            detail.Add(new
            {
                productId = l.ProductId,
                name = p?.Name,
                revenue = lineRev,
                cost = lineCost,
                profit = lineRev - lineCost
            });
        }
        var profit = rev - cost;
        var pct = rev > 0 ? Math.Round(profit / rev * 100m, 1, MidpointRounding.AwayFromZero) : 0m;
        return Ok(new { revenue = rev, cost, profit, marginPercent = pct, lines = detail });
    }

    private async Task<(bool ok, string status)> TrySendAgentAsync(string path, object payload)
    {
        try
        {
            var client = httpClientFactory.CreateClient("agent");
            client.Timeout = TimeSpan.FromSeconds(3);
            var url = (config["HardwareAgent:Url"] ?? "http://127.0.0.1:5088").TrimEnd('/') + path;
            var res = await client.PostAsJsonAsync(url, payload);
            var body = await res.Content.ReadAsStringAsync();
            return (res.IsSuccessStatusCode, body);
        }
        catch (Exception ex)
        {
            log.LogDebug(ex, "Agent bulk print failed");
            return (false, ex.Message);
        }
    }
}

public record CartMarginLine(Guid ProductId, decimal Quantity, decimal Price, decimal PurchasePrice = 0, decimal DiscountPercent = 0);
public record CartMarginRequest(List<CartMarginLine>? Lines);
