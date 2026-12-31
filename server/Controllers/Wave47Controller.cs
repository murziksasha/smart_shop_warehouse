using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record PosCashMoveRequest(Guid AccountingCenterId, string Kind, decimal Amount, string? Description);
public record CloneDocumentRequest(bool PostImmediately = false);

/// <summary>Wave 47: live shift summary, doc clone, product sales history, POS cash move.</summary>
[ApiController]
[Authorize]
[Route("api")]
public class Wave47Controller(
    AppDbContext db,
    DocumentService documents,
    CashBookService cashBook,
    ReportService reports) : ControllerBase
{
    private Guid UserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }

    /// <summary>Live shift KPIs: sales, avg check, top products, expected drawer cash.</summary>
    [HttpGet("cash/shift/{id:guid}/live-summary")]
    [RequirePermission(Permissions.PosUse, Permissions.ReportsView)]
    public async Task<ActionResult> LiveShiftSummary(Guid id)
    {
        var shift = await db.CashShifts.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
        if (shift is null) return NotFound(new { message = "Зміну не знайдено" });
        if (!await User.CanAccessCenterAsync(db, UserId(), shift.AccountingCenterId, Permissions.ReportsView))
            return Forbid();

        var baseReport = await reports.ShiftReportAsync(id);

        var saleDocs = await db.Documents.AsNoTracking()
            .Include(d => d.Lines).ThenInclude(l => l.Product)
            .Where(d => d.CashShiftId == id && d.Status == DocumentStatus.Posted && d.Type == DocumentType.Sale)
            .ToListAsync();

        var top = saleDocs
            .SelectMany(d => d.Lines)
            .GroupBy(l => new { l.ProductId, Name = l.Product?.Name ?? "?" })
            .Select(g => new
            {
                productId = g.Key.ProductId,
                name = g.Key.Name,
                qty = g.Sum(x => x.Quantity),
                revenue = g.Sum(x => x.Amount)
            })
            .OrderByDescending(x => x.revenue)
            .Take(8)
            .ToList();

        var salesCount = baseReport.SalesCount;
        var avgCheck = salesCount > 0
            ? Math.Round(baseReport.Revenue / salesCount, 2, MidpointRounding.AwayFromZero)
            : 0m;

        // expected cash in drawer: opening + net cash sales - net cash returns - cashbook out/collection + in
        var returnCash = await db.Documents.AsNoTracking()
            .Where(d => d.CashShiftId == id && d.Status == DocumentStatus.Posted && d.Type == DocumentType.CustomerReturn)
            .Select(d => new { d.TotalAmount, d.PaidCash, d.PaidCard, d.PaidBonus, d.PaidGiftCert })
            .ToListAsync();
        var returnsCashOut = returnCash.Sum(r => Math.Min(r.PaidCash, Math.Max(0m, r.TotalAmount - r.PaidCard - r.PaidBonus - r.PaidGiftCert)));

        var cashMoves = await db.CashBookEntries.AsNoTracking()
            .Where(e => e.AccountingCenterId == shift.AccountingCenterId && e.EntryDate >= shift.OpenedAt)
            .ToListAsync();
        var cashIn = cashMoves.Where(e => e.Kind == "in").Sum(e => e.Amount);
        var cashOut = cashMoves.Where(e => e.Kind is "out" or "collection").Sum(e => e.Amount);
        var expectedCash = shift.OpeningCash + baseReport.SalesCash - returnsCashOut - cashOut + cashIn;

        var held = await db.HeldReceipts.AsNoTracking().CountAsync(h => h.UserId == UserId());

        return Ok(new
        {
            shiftId = id,
            isOpen = shift.IsOpen,
            openedAt = shift.OpenedAt,
            salesCount = baseReport.SalesCount,
            returnCount = baseReport.ReturnCount,
            salesCash = baseReport.SalesCash,
            salesCard = baseReport.SalesCard,
            netSales = baseReport.Revenue,
            avgCheck,
            openingCash = shift.OpeningCash,
            expectedCash = Math.Round(expectedCash, 2, MidpointRounding.AwayFromZero),
            cashBookIn = cashIn,
            cashBookOut = cashOut,
            heldCount = held,
            topProducts = top
        });
    }

    /// <summary>Clone document lines into a new draft (same type/warehouse/partner).</summary>
    [HttpPost("documents/{id:guid}/clone")]
    [RequirePermission(Permissions.DocumentsPost, Permissions.PosUse)]
    public async Task<ActionResult> CloneDocument(Guid id, [FromBody] CloneDocumentRequest? body)
    {
        var src = await db.Documents.AsNoTracking()
            .Include(d => d.Lines)
            .FirstOrDefaultAsync(d => d.Id == id);
        if (src is null) return NotFound(new { message = "Документ не знайдено" });
        if (!User.HasPermission(Permissions.DocumentsPost) && src.Type is not (DocumentType.Sale or DocumentType.CustomerReturn))
            return Forbid();
        if (src.Lines.Count == 0)
            return BadRequest(new { message = "Немає рядків для копіювання" });

        try
        {
            var dto = await documents.CreateAsync(new CreateDocumentRequest(
                Type: src.Type,
                WarehouseId: src.WarehouseId,
                PartnerId: src.PartnerId,
                CashShiftId: null,
                RelatedDocumentId: null,
                TargetWarehouseId: src.TargetWarehouseId,
                Comment: $"[Копія {src.Number}] {src.Comment}".Trim(),
                Lines: src.Lines.OrderBy(l => l.LineNo).Select(l => new DocumentLineInput(
                    l.ProductId,
                    l.Quantity,
                    l.Price,
                    l.PurchasePrice,
                    l.DiscountPercent,
                    null,
                    l.BookQuantity
                )).ToList(),
                PaidCash: 0,
                PaidCard: 0,
                PostImmediately: body?.PostImmediately ?? false
            ), UserId());
            return Ok(dto);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>Recent sale lines for a product (product card / analytics).</summary>
    [HttpGet("products/{id:guid}/sales-history")]
    [RequirePermission(Permissions.ProductsView, Permissions.ReportsView, Permissions.PosUse)]
    public async Task<ActionResult> ProductSalesHistory(Guid id, [FromQuery] int take = 20)
    {
        take = Math.Clamp(take, 1, 100);
        var product = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        if (product is null) return NotFound();

        var lines = await db.DocumentLines.AsNoTracking()
            .Include(l => l.Document)
            .Where(l => l.ProductId == id
                        && l.Document != null
                        && l.Document.Type == DocumentType.Sale
                        && l.Document.Status == DocumentStatus.Posted)
            .OrderByDescending(l => l.Document!.PostedAt ?? l.Document.DocumentDate)
            .Take(take)
            .Select(l => new
            {
                documentId = l.DocumentId,
                number = l.Document!.Number,
                date = l.Document.PostedAt ?? l.Document.DocumentDate,
                l.Quantity,
                l.Price,
                amount = l.Amount,
                l.DiscountPercent
            })
            .ToListAsync();

        var totalQty = lines.Sum(l => l.Quantity);
        var totalRev = lines.Sum(l => l.amount);

        return Ok(new
        {
            productId = id,
            name = product.Name,
            items = lines,
            totalQty,
            totalRevenue = totalRev
        });
    }

    /// <summary>POS quick cash in/out/collection for open shift center.</summary>
    [HttpPost("pos/cash-move")]
    [RequirePermission(Permissions.PosUse, Permissions.FinanceEdit)]
    public async Task<ActionResult> PosCashMove([FromBody] PosCashMoveRequest body)
    {
        if (!await User.CanAccessCenterAsync(db, UserId(), body.AccountingCenterId, Permissions.FinanceEdit))
            return Forbid();
        try
        {
            var e = await cashBook.AddAsync(
                body.AccountingCenterId,
                body.Kind,
                body.Amount,
                body.Description ?? "POS",
                UserId());
            return Ok(new
            {
                e.Id,
                e.Kind,
                e.Amount,
                e.Description,
                e.EntryDate
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
