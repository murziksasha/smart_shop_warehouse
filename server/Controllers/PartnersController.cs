using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record PartnerDto(
    Guid Id,
    string Name,
    PartnerKind Kind,
    string? Phone,
    string? Email,
    string? Address,
    string? DiscountCardCode,
    decimal DiscountPercent,
    decimal BonusBalance,
    string? Notes,
    bool IsActive
);

public record PartnerInput(
    string Name,
    PartnerKind Kind,
    string? Phone,
    string? Email,
    string? Address,
    string? DiscountCardCode,
    decimal DiscountPercent,
    string? Notes
);

[ApiController]
[Authorize]
[Route("api/partners")]
public class PartnersController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<PartnerDto>>> List([FromQuery] PartnerKind? kind, [FromQuery] string? q)
    {
        var query = db.Partners.Where(p => p.IsActive);
        if (kind.HasValue)
            query = query.Where(p => p.Kind == kind || p.Kind == PartnerKind.Both);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(p =>
                p.Name.Contains(term) ||
                (p.Phone != null && p.Phone.Contains(term)) ||
                (p.DiscountCardCode != null && p.DiscountCardCode.Contains(term)));
        }

        var items = await query.OrderBy(p => p.Name).Take(200).ToListAsync();
        return Ok(items.Select(Map).ToList());
    }

    [HttpGet("by-card/{code}")]
    public async Task<ActionResult<PartnerDto>> ByCard(string code)
    {
        var p = await db.Partners.FirstOrDefaultAsync(x => x.DiscountCardCode == code && x.IsActive);
        return p is null ? NotFound(new { message = "Картку не знайдено" }) : Ok(Map(p));
    }

    [HttpPost]
    public async Task<ActionResult<PartnerDto>> Create([FromBody] PartnerInput input)
    {
        var partner = new Partner
        {
            Name = input.Name.Trim(),
            Kind = input.Kind,
            Phone = input.Phone,
            Email = input.Email,
            Address = input.Address,
            DiscountCardCode = input.DiscountCardCode,
            DiscountPercent = input.DiscountPercent,
            Notes = input.Notes
        };
        db.Partners.Add(partner);
        await db.SaveChangesAsync();
        return Ok(Map(partner));
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<PartnerDto>> Update(Guid id, [FromBody] PartnerInput input)
    {
        var partner = await db.Partners.FindAsync(id);
        if (partner is null) return NotFound();
        partner.Name = input.Name.Trim();
        partner.Kind = input.Kind;
        partner.Phone = input.Phone;
        partner.Email = input.Email;
        partner.Address = input.Address;
        partner.DiscountCardCode = input.DiscountCardCode;
        partner.DiscountPercent = input.DiscountPercent;
        partner.Notes = input.Notes;
        await db.SaveChangesAsync();
        return Ok(Map(partner));
    }

    private static PartnerDto Map(Partner p) => new(
        p.Id, p.Name, p.Kind, p.Phone, p.Email, p.Address,
        p.DiscountCardCode, p.DiscountPercent, p.BonusBalance, p.Notes, p.IsActive
    );
}
