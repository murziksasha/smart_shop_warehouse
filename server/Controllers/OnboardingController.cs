using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record OnboardingStatusDto(
    bool Completed,
    string CompanyName,
    string? LegalName,
    string? TaxId,
    string DefaultWarehouseName,
    string DefaultCenterName,
    bool MustChangePassword
);

public record OnboardingCompleteRequest(
    string CompanyName,
    string? LegalName,
    string? TaxId,
    string? StoreName,
    string? WarehouseName,
    string? NewPassword,
    string? CurrentPassword
);

[ApiController]
[Authorize]
[Route("api/onboarding")]
public class OnboardingController(AppDbContext db, AuthService auth) : ControllerBase
{
    [HttpGet("status")]
    public async Task<ActionResult<OnboardingStatusDto>> Status()
    {
        var company = await db.Companies.AsNoTracking().FirstOrDefaultAsync();
        var wh = await db.Warehouses.AsNoTracking().Include(w => w.AccountingCenter)
            .OrderByDescending(w => w.IsDefault).FirstOrDefaultAsync();
        var userId = GetUserId();
        var user = userId is null ? null : await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);

        return Ok(new OnboardingStatusDto(
            company?.OnboardingCompleted ?? false,
            company?.Name ?? "Мій магазин",
            company?.LegalName,
            company?.TaxId,
            wh?.Name ?? "Склад",
            wh?.AccountingCenter?.Name ?? "Магазин",
            user?.MustChangePassword ?? false
        ));
    }

    [HttpPost("complete")]
    [RequirePermission(Permissions.SettingsManage)]
    public async Task<ActionResult> Complete([FromBody] OnboardingCompleteRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.CompanyName))
            return BadRequest(new { message = "Назва компанії обов'язкова" });

        var company = await db.Companies.FirstOrDefaultAsync();
        if (company is null)
            return BadRequest(new { message = "Компанію не знайдено" });

        company.Name = req.CompanyName.Trim();
        company.LegalName = string.IsNullOrWhiteSpace(req.LegalName) ? null : req.LegalName.Trim();
        company.TaxId = string.IsNullOrWhiteSpace(req.TaxId) ? null : req.TaxId.Trim();
        company.OnboardingCompleted = true;

        if (!string.IsNullOrWhiteSpace(req.StoreName))
        {
            var store = await db.AccountingCenters.FirstOrDefaultAsync(c => !c.IsWarehouse);
            if (store is not null) store.Name = req.StoreName.Trim();
        }

        if (!string.IsNullOrWhiteSpace(req.WarehouseName))
        {
            var wh = await db.Warehouses.OrderByDescending(w => w.IsDefault).FirstOrDefaultAsync();
            if (wh is not null) wh.Name = req.WarehouseName.Trim();
        }

        LoginResponse? relogin = null;
        var userId = GetUserId();
        if (userId is not null
            && !string.IsNullOrWhiteSpace(req.NewPassword)
            && !string.IsNullOrWhiteSpace(req.CurrentPassword))
        {
            var (ok, error, token) = await auth.ChangePasswordAsync(
                userId.Value, req.CurrentPassword!, req.NewPassword!);
            if (!ok) return BadRequest(new { message = error });
            relogin = token;
        }

        await db.SaveChangesAsync();
        return Ok(new
        {
            completed = true,
            company = company.Name,
            token = relogin?.Token,
            user = relogin?.User,
            mustChangePassword = relogin?.MustChangePassword ?? false
        });
    }

    private Guid? GetUserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return id is not null && Guid.TryParse(id, out var g) ? g : null;
    }
}
