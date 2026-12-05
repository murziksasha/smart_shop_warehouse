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

/// <summary>Wave 46: last sale, low-stock digest, documents CSV export.</summary>
[ApiController]
[Authorize]
[Route("api")]
public class Wave46Controller(AppDbContext db, StockLimitService limits) : ControllerBase
{
    private Guid UserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }

    /// <summary>Last posted sale for open shift (prefer) or current user today.</summary>
    [HttpGet("pos/last-sale")]
    [RequirePermission(Permissions.PosUse, Permissions.DocumentsView)]
    public async Task<ActionResult> LastSale([FromQuery] Guid? cashShiftId = null)
    {
        var q = db.Documents.AsNoTracking()
            .Include(d => d.Lines).ThenInclude(l => l.Product)
            .Include(d => d.Partner)
            .Where(d => d.Type == DocumentType.Sale && d.Status == DocumentStatus.Posted);

        if (cashShiftId.HasValue)
            q = q.Where(d => d.CashShiftId == cashShiftId);
        else
        {
            var openShift = await db.CashShifts.AsNoTracking()
                .Where(s => s.ClosedAt == null)
                .OrderByDescending(s => s.OpenedAt)
                .FirstOrDefaultAsync();
            if (openShift is not null)
                q = q.Where(d => d.CashShiftId == openShift.Id);
            else
            {
                var uid = UserId();
                var dayStart = DateTime.UtcNow.Date;
                q = q.Where(d => d.CreatedByUserId == uid && d.DocumentDate >= dayStart);
            }
        }

        var doc = await q.OrderByDescending(d => d.PostedAt ?? d.DocumentDate).FirstOrDefaultAsync();
        if (doc is null)
            return Ok(new { found = false });

        return Ok(new
        {
            found = true,
            id = doc.Id,
            number = doc.Number,
            totalAmount = doc.TotalAmount,
            documentDate = doc.DocumentDate,
            partnerName = doc.Partner?.Name,
            fiscalFiscalNumber = doc.FiscalFiscalNumber,
            lineCount = doc.Lines.Count,
            lines = doc.Lines.OrderBy(l => l.LineNo).Select(l => new
            {
                l.ProductId,
                name = l.Product?.Name,
                l.Quantity,
                l.Price,
                amount = l.Amount
            }).Take(40)
        });
    }

    /// <summary>Compact low-stock digest for dashboard / POS toast.</summary>
    [HttpGet("warehouse/low-stock/digest")]
    [RequirePermission(Permissions.WarehouseView, Permissions.ReportsView, Permissions.PosUse)]
    public async Task<ActionResult> LowStockDigest(
        [FromQuery] Guid? warehouseId = null,
        [FromQuery] int take = 8)
    {
        take = Math.Clamp(take, 1, 30);
        var all = await limits.LowStockAsync(warehouseId);
        var items = all.Take(take).ToList();
        return Ok(new
        {
            count = all.Count,
            take,
            items
        });
    }

    /// <summary>Export journal as CSV (respects type/status/q filters).</summary>
    [HttpGet("documents/export")]
    [RequirePermission(Permissions.DocumentsView, Permissions.ReportsView)]
    public async Task<IActionResult> ExportDocuments(
        [FromQuery] DocumentType? type = null,
        [FromQuery] DocumentStatus? status = null,
        [FromQuery] string? q = null,
        [FromQuery] int take = 5000)
    {
        take = Math.Clamp(take, 1, 20_000);
        var query = db.Documents.AsNoTracking()
            .Include(d => d.Partner)
            .AsQueryable();
        if (type.HasValue) query = query.Where(d => d.Type == type);
        if (status.HasValue) query = query.Where(d => d.Status == status);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(d =>
                d.Number.Contains(term) ||
                (d.Comment != null && d.Comment.Contains(term)) ||
                (d.FiscalFiscalNumber != null && d.FiscalFiscalNumber.Contains(term)) ||
                (d.Partner != null && d.Partner.Name.Contains(term)));
        }

        var rows = await query
            .OrderByDescending(d => d.DocumentDate)
            .Take(take)
            .Select(d => new
            {
                d.Number,
                Type = d.Type.ToString(),
                Status = d.Status.ToString(),
                d.DocumentDate,
                Partner = d.Partner != null ? d.Partner.Name : "",
                d.TotalAmount,
                d.PaidCash,
                d.PaidCard,
                Fiscal = d.FiscalFiscalNumber ?? "",
                d.Comment
            })
            .ToListAsync();

        var sb = new StringBuilder();
        sb.AppendLine("number;type;status;date;partner;total;cash;card;fiscal;comment");
        foreach (var r in rows)
        {
            sb.Append(Csv(r.Number)).Append(';')
                .Append(r.Type).Append(';')
                .Append(r.Status).Append(';')
                .Append(r.DocumentDate.ToString("o")).Append(';')
                .Append(Csv(r.Partner)).Append(';')
                .Append(r.TotalAmount.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(';')
                .Append(r.PaidCash.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(';')
                .Append(r.PaidCard.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(';')
                .Append(Csv(r.Fiscal)).Append(';')
                .Append(Csv(r.Comment)).AppendLine();
        }

        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8", $"documents-{DateTime.UtcNow:yyyyMMddHHmm}.csv");
    }

    static string Csv(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        if (s.Contains(';') || s.Contains('"') || s.Contains('\n'))
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        return s;
    }
}
