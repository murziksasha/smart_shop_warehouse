using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record BulkCancelRequest(List<Guid> Ids, string? Reason);

/// <summary>Wave 45: bulk cancel, scale barcode resolve, partner balance one.</summary>
[ApiController]
[Authorize]
[Route("api")]
public class Wave45Controller(
    AppDbContext db,
    DocumentService documents,
    AuditService audit) : ControllerBase
{
    private Guid UserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }

    /// <summary>Bulk cancel / storno up to 50 documents.</summary>
    [HttpPost("documents/bulk-cancel")]
    [RequirePermission(Permissions.DocumentsPost)]
    public async Task<ActionResult> BulkCancel([FromBody] BulkCancelRequest body)
    {
        if (body.Ids is null || body.Ids.Count == 0)
            return BadRequest(new { message = "Порожній список" });
        var ids = body.Ids.Take(50).ToList();
        var reason = string.IsNullOrWhiteSpace(body.Reason) ? "Масове скасування" : body.Reason.Trim();
        var ok = new List<object>();
        var fail = new List<object>();
        foreach (var id in ids)
        {
            try
            {
                var doc = await documents.CancelAsync(id, UserId(), reason);
                ok.Add(new { id, number = doc.Number });
            }
            catch (Exception ex)
            {
                fail.Add(new { id, message = ex.Message });
            }
        }
        await audit.LogAsync(UserId(), "bulk_cancel", "Document", null, $"ok={ok.Count};fail={fail.Count}");
        return Ok(new { cancelled = ok.Count, failed = fail.Count, ok, fail });
    }

    /// <summary>
    /// Resolve scan code: exact barcode, scale weight EAN-13 (2+PLU+grams), or article PLU.
    /// Returns product + quantity (weight kg for scale barcodes).
    /// </summary>
    [HttpGet("products/resolve-scan/{code}")]
    [RequirePermission(Permissions.ProductsView, Permissions.PosUse)]
    public async Task<ActionResult> ResolveScan(string code)
    {
        code = Uri.UnescapeDataString(code ?? "").Trim();
        if (string.IsNullOrWhiteSpace(code))
            return BadRequest(new { message = "Порожній код" });

        // 1) exact barcode
        var exact = await db.Products.AsNoTracking()
            .Include(p => p.ProductType)
            .FirstOrDefaultAsync(p => p.Barcode == code && p.IsActive);
        if (exact is not null)
        {
            return Ok(new
            {
                source = "exact",
                quantity = 1m,
                weightKg = (decimal?)null,
                product = MapProduct(exact)
            });
        }

        // 2) scale barcode 2+PLU+grams
        if (BarcodeUtil.TryParseScaleBarcode(code, out var productKey, out var plu, out var weightKg))
        {
            var byPrefix = await db.Products.AsNoTracking()
                .Include(p => p.ProductType)
                .Where(p => p.IsActive && p.Barcode != null && p.Barcode.StartsWith(productKey))
                .OrderBy(p => p.Barcode!.Length)
                .FirstOrDefaultAsync();

            if (byPrefix is null)
            {
                byPrefix = await db.Products.AsNoTracking()
                    .Include(p => p.ProductType)
                    .FirstOrDefaultAsync(p =>
                        p.IsActive &&
                        p.Article != null &&
                        (p.Article == plu || p.Article == plu.TrimStart('0') || p.Article.EndsWith(plu)));
            }

            if (byPrefix is not null)
            {
                return Ok(new
                {
                    source = "scale",
                    quantity = weightKg,
                    weightKg,
                    plu,
                    productKey,
                    product = MapProduct(byPrefix)
                });
            }

            return NotFound(new { message = $"Ваговий код: товар PLU {plu} не знайдено", plu, weightKg });
        }

        // 3) fallback search by q
        var hit = await db.Products.AsNoTracking()
            .Include(p => p.ProductType)
            .Where(p => p.IsActive && (
                (p.Barcode != null && p.Barcode.Contains(code)) ||
                (p.Article != null && p.Article.Contains(code)) ||
                p.Name.Contains(code)))
            .OrderBy(p => p.Name)
            .FirstOrDefaultAsync();
        if (hit is null)
            return NotFound(new { message = "Товар не знайдено" });

        return Ok(new
        {
            source = "search",
            quantity = 1m,
            weightKg = (decimal?)null,
            product = MapProduct(hit)
        });
    }

    /// <summary>Single partner AR/AP + bonus (for POS / partner card).</summary>
    [HttpGet("partners/{id:guid}/balance")]
    [RequirePermission(Permissions.PartnersView, Permissions.PosUse, Permissions.FinanceView)]
    public async Task<ActionResult> PartnerBalance(Guid id)
    {
        var p = await db.Partners.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();

        var docs = await db.Documents.AsNoTracking()
            .Where(d => d.Status == DocumentStatus.Posted && d.PartnerId == id)
            .Select(d => new
            {
                d.Type,
                d.TotalAmount,
                d.PaidCash,
                d.PaidCard,
                d.PaidBonus,
                d.PaidGiftCert,
                d.InvoiceStage
            })
            .ToListAsync();

        var settlements = await db.PartnerSettlements.AsNoTracking()
            .Where(s => s.PartnerId == id)
            .Select(s => new { s.Kind, s.Amount })
            .ToListAsync();
        var settledFromCustomer = settlements.Where(s => s.Kind == "from_customer").Sum(s => s.Amount);
        var settledToSupplier = settlements.Where(s => s.Kind == "to_supplier").Sum(s => s.Amount);

        var receivable = Math.Max(0, docs
            .Where(d => d.Type == DocumentType.Invoice
                        && d.InvoiceStage != InvoiceStage.Paid
                        && d.InvoiceStage != InvoiceStage.Cancelled)
            .Sum(d => Math.Max(0, d.TotalAmount - (d.PaidCash + d.PaidCard + d.PaidBonus + d.PaidGiftCert))) - settledFromCustomer);
        var payable = Math.Max(0, docs
            .Where(d => d.Type == DocumentType.Receipt)
            .Sum(d => Math.Max(0, d.TotalAmount - (d.PaidCash + d.PaidCard))) - settledToSupplier);

        return Ok(new
        {
            partnerId = p.Id,
            name = p.Name,
            bonusBalance = p.BonusBalance,
            discountPercent = p.DiscountPercent,
            receivable,
            payable,
            balance = receivable - payable
        });
    }

    private static object MapProduct(Domain.Product p) => new
    {
        id = p.Id,
        name = p.Name,
        article = p.Article,
        barcode = p.Barcode,
        unit = p.Unit,
        purchasePrice = p.PurchasePrice,
        retailPrice = p.RetailPrice,
        wholesalePrice = p.WholesalePrice,
        productTypeId = p.ProductTypeId,
        productTypeName = p.ProductType?.Name,
        isService = p.IsService,
        isActive = p.IsActive,
        isWeighted = p.IsWeighted
    };
}
