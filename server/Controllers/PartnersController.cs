using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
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
    [RequirePermission(Permissions.PartnersView, Permissions.PosUse)]
    public async Task<ActionResult<List<PartnerDto>>> List([FromQuery] PartnerKind? kind, [FromQuery] string? q)
    {
        var query = BuildQuery(kind, q);
        var items = await query.OrderBy(p => p.Name).Take(200).ToListAsync();
        return Ok(items.Select(Map).ToList());
    }

    /// <summary>Wave 30: server-side pagination for large partner lists.</summary>
    [HttpGet("page")]
    [RequirePermission(Permissions.PartnersView, Permissions.PosUse)]
    public async Task<ActionResult> Page(
        [FromQuery] PartnerKind? kind,
        [FromQuery] string? q,
        [FromQuery] int skip = 0,
        [FromQuery] int take = 50)
    {
        skip = Math.Max(0, skip);
        take = Math.Clamp(take, 1, 100);
        var query = BuildQuery(kind, q);
        var total = await query.CountAsync();
        var items = await query.OrderBy(p => p.Name).Skip(skip).Take(take).ToListAsync();
        return Ok(new { items = items.Select(Map).ToList(), total, skip, take });
    }

    /// <summary>Wave 41: full partners export for Excel (cap 20k).</summary>
    [HttpGet("export-all")]
    [RequirePermission(Permissions.PartnersView, Permissions.PartnersEdit)]
    public async Task<ActionResult> ExportAll(
        [FromQuery] PartnerKind? kind,
        [FromQuery] string? q,
        [FromQuery] int max = 20000)
    {
        max = Math.Clamp(max, 1, 20_000);
        var query = BuildQuery(kind, q);
        var total = await query.CountAsync();
        var items = await query.OrderBy(p => p.Name).Take(max).ToListAsync();
        return Ok(new
        {
            items = items.Select(Map).ToList(),
            total,
            truncated = total > max,
            max
        });
    }

    private IQueryable<Partner> BuildQuery(PartnerKind? kind, string? q)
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
        return query;
    }

    [HttpGet("by-card/{code}")]
    [RequirePermission(Permissions.PartnersView, Permissions.PosUse)]
    public async Task<ActionResult<PartnerDto>> ByCard(string code)
    {
        var p = await db.Partners.FirstOrDefaultAsync(x => x.DiscountCardCode == code && x.IsActive);
        return p is null ? NotFound(new { message = "Картку не знайдено" }) : Ok(Map(p));
    }

    /// <summary>Wave 42: deep-link partner by id.</summary>
    [HttpGet("{id:guid}")]
    [RequirePermission(Permissions.PartnersView, Permissions.PosUse)]
    public async Task<ActionResult<PartnerDto>> Get(Guid id)
    {
        var p = await db.Partners.FirstOrDefaultAsync(x => x.Id == id);
        return p is null ? NotFound() : Ok(Map(p));
    }

    [HttpPost]
    [RequirePermission(Permissions.PartnersEdit)]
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
    [RequirePermission(Permissions.PartnersEdit)]
    public async Task<ActionResult<PartnerDto>> Update(Guid id, [FromBody] PartnerInput input)
    {
        var partner = await db.Partners.FindAsync(id);
        if (partner is null) return NotFound();
        if (string.IsNullOrWhiteSpace(input.Name))
            return BadRequest(new { message = "Назва обов'язкова" });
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

    public record PartnerPatch(
        string? Name = null,
        PartnerKind? Kind = null,
        string? Phone = null,
        string? Email = null,
        string? Address = null,
        string? DiscountCardCode = null,
        decimal? DiscountPercent = null,
        string? Notes = null,
        bool? IsActive = null
    );

    [HttpPatch("{id:guid}")]
    [RequirePermission(Permissions.PartnersEdit)]
    public async Task<ActionResult<PartnerDto>> Patch(Guid id, [FromBody] PartnerPatch input)
    {
        var partner = await db.Partners.FindAsync(id);
        if (partner is null) return NotFound();

        if (input.Name is not null)
        {
            if (string.IsNullOrWhiteSpace(input.Name))
                return BadRequest(new { message = "Назва не може бути порожньою" });
            partner.Name = input.Name.Trim();
        }
        if (input.Kind is { } k) partner.Kind = k;
        if (input.Phone is not null) partner.Phone = string.IsNullOrWhiteSpace(input.Phone) ? null : input.Phone.Trim();
        if (input.Email is not null) partner.Email = string.IsNullOrWhiteSpace(input.Email) ? null : input.Email.Trim();
        if (input.Address is not null) partner.Address = string.IsNullOrWhiteSpace(input.Address) ? null : input.Address.Trim();
        if (input.DiscountCardCode is not null)
            partner.DiscountCardCode = string.IsNullOrWhiteSpace(input.DiscountCardCode) ? null : input.DiscountCardCode.Trim();
        if (input.DiscountPercent is { } dp)
        {
            if (dp < 0 || dp > 100) return BadRequest(new { message = "Знижка 0–100%" });
            partner.DiscountPercent = dp;
        }
        if (input.Notes is not null) partner.Notes = input.Notes;
        if (input.IsActive is { } active) partner.IsActive = active;

        await db.SaveChangesAsync();
        return Ok(Map(partner));
    }

    private static PartnerDto Map(Partner p) => new(
        p.Id, p.Name, p.Kind, p.Phone, p.Email, p.Address,
        p.DiscountCardCode, p.DiscountPercent, p.BonusBalance, p.Notes, p.IsActive
    );
}
