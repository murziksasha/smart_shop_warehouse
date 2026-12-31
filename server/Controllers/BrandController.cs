using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record BrandDto(string Name, string Mark, string Accent, string? LogoDataUrl);

public record BrandInput(string? Name, string? Mark, string? Accent, string? LogoDataUrl);

/// <summary>Wave 24: white-label brand stored in AppSettings (synced across stations).</summary>
[ApiController]
[Route("api/company/brand")]
public class BrandController(AppDbContext db) : ControllerBase
{
    const string KName = "brand.name";
    const string KMark = "brand.mark";
    const string KAccent = "brand.accent";
    const string KLogo = "brand.logo";

    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<BrandDto>> Get()
    {
        var map = await LoadMapAsync();
        return Ok(new BrandDto(
            map.GetValueOrDefault(KName) ?? "Торг Софт",
            map.GetValueOrDefault(KMark) ?? "ТС",
            map.GetValueOrDefault(KAccent) ?? "",
            map.GetValueOrDefault(KLogo)
        ));
    }

    [HttpPut]
    [Authorize]
    [RequirePermission(Permissions.SettingsManage)]
    public async Task<ActionResult<BrandDto>> Put([FromBody] BrandInput input)
    {
        if (input.Name != null)
        {
            var name = input.Name.Trim().Length == 0 ? "Торг Софт" : input.Name.Trim();
            await UpsertAsync(KName, name);
            // Wave 29: keep Company.Name in sync for reports / legacy
            var company = await db.Companies.FirstOrDefaultAsync();
            if (company is not null)
            {
                company.Name = name;
            }
        }
        if (input.Mark != null)
            await UpsertAsync(KMark, input.Mark.Trim().Length == 0 ? "ТС" : input.Mark.Trim()[..Math.Min(3, input.Mark.Trim().Length)]);
        if (input.Accent != null)
        {
            var accent = input.Accent.Trim();
            if (accent.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(accent, "^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6})$"))
                return BadRequest(new { message = "Невірний hex-колір акценту (#RGB або #RRGGBB)" });
            await UpsertAsync(KAccent, accent);
        }
        if (input.LogoDataUrl != null)
        {
            // Cap logo data URL ~1.5MB base64; raster images only (no SVG script vectors)
            if (input.LogoDataUrl.Length > 2_000_000)
                return BadRequest(new { message = "Логотип завеликий (макс ~1.5 МБ)" });
            if (input.LogoDataUrl.Length > 0 &&
                !input.LogoDataUrl.StartsWith("data:image/png;", StringComparison.OrdinalIgnoreCase) &&
                !input.LogoDataUrl.StartsWith("data:image/jpeg;", StringComparison.OrdinalIgnoreCase) &&
                !input.LogoDataUrl.StartsWith("data:image/webp;", StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { message = "Логотип має бути PNG, JPEG або WebP data URL" });
            await UpsertAsync(KLogo, input.LogoDataUrl);
        }
        await db.SaveChangesAsync();
        return await Get();
    }

    async Task<Dictionary<string, string>> LoadMapAsync()
    {
        var keys = new[] { KName, KMark, KAccent, KLogo };
        var rows = await db.AppSettings.AsNoTracking().Where(s => keys.Contains(s.Key)).ToListAsync();
        return rows.ToDictionary(r => r.Key, r => r.Value ?? "");
    }

    async Task UpsertAsync(string key, string value)
    {
        var row = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == key);
        if (row is null)
            db.AppSettings.Add(new AppSetting { Key = key, Value = value });
        else
            row.Value = value;
    }
}
