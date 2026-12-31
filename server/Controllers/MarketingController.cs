using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record PromoInput(Guid? Id, string Name, PromoKind Kind, decimal Value, Guid? ProductId, Guid? ProductTypeId, decimal? MinQuantity, bool IsActive);
public record IssueCertRequest(decimal Amount, DateTime? ExpiresAt);
public record RedeemPreviewRequest(string Code);

[ApiController]
[Authorize]
[Route("api/marketing")]
public class MarketingController(AppDbContext db, MarketingService marketing) : ControllerBase
{
    [HttpGet("promos")]
    [RequirePermission(Permissions.PartnersView, Permissions.PosUse, Permissions.PartnersEdit)]
    public async Task<ActionResult> Promos() => Ok(await marketing.ListPromosAsync());

    [HttpPost("promos")]
    [RequirePermission(Permissions.PartnersEdit)]
    public async Task<ActionResult> SavePromo([FromBody] PromoInput input)
    {
        var rule = new PromoRule
        {
            Id = input.Id ?? Guid.NewGuid(),
            Name = input.Name,
            Kind = input.Kind,
            Value = input.Value,
            ProductId = input.ProductId,
            ProductTypeId = input.ProductTypeId,
            MinQuantity = input.MinQuantity,
            IsActive = input.IsActive
        };
        return Ok(await marketing.UpsertPromoAsync(rule));
    }

    [HttpGet("certificates")]
    [RequirePermission(Permissions.PartnersView, Permissions.PosUse, Permissions.PartnersEdit)]
    public async Task<ActionResult> Certificates() =>
        Ok(await db.GiftCertificates.OrderByDescending(c => c.CreatedAt).Take(100).ToListAsync());

    [HttpPost("certificates")]
    [RequirePermission(Permissions.PartnersEdit)]
    public async Task<ActionResult> Issue([FromBody] IssueCertRequest req)
    {
        try
        {
            return Ok(await marketing.IssueCertificateAsync(req.Amount, req.ExpiresAt, null));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("certificates/{code}")]
    [RequirePermission(Permissions.PartnersView, Permissions.PosUse)]
    public async Task<ActionResult> GetCert(string code)
    {
        var c = await db.GiftCertificates.FirstOrDefaultAsync(x => x.Code == code);
        return c is null ? NotFound(new { message = "Не знайдено" }) : Ok(c);
    }

    [HttpGet("partners/{id:guid}/crm")]
    [RequirePermission(Permissions.PartnersView)]
    public async Task<ActionResult> PartnerCrm(Guid id)
    {
        var partner = await db.Partners.FindAsync(id);
        if (partner is null) return NotFound();

        var sales = await db.Documents
            .Include(d => d.Lines)
            .Where(d => d.PartnerId == id && d.Status == DocumentStatus.Posted
                        && (d.Type == DocumentType.Sale || d.Type == DocumentType.Invoice || d.Type == DocumentType.CustomerReturn))
            .OrderByDescending(d => d.DocumentDate)
            .Take(50)
            .Select(d => new
            {
                d.Id, d.Number, d.Type, d.TotalAmount, d.DocumentDate, d.BonusEarned, d.FiscalStatus
            })
            .ToListAsync();

        var bonuses = await db.BonusLedgers
            .Where(b => b.PartnerId == id)
            .OrderByDescending(b => b.CreatedAt)
            .Take(50)
            .ToListAsync();

        return Ok(new
        {
            partner,
            sales,
            bonuses,
            totals = new
            {
                salesSum = sales.Where(s => (DocumentType)s.Type == DocumentType.Sale).Sum(s => s.TotalAmount),
                checks = sales.Count(s => (DocumentType)s.Type == DocumentType.Sale)
            }
        });
    }
}
