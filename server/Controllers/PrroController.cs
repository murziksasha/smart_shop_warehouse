using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

[ApiController]
[Authorize]
[Route("api/prro")]
public class PrroController(PrroService prro, AppDbContext db, AuditService audit) : ControllerBase
{
    private const string SecretMask = "********";
    private Guid? UserId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var id) ? id : null;

    [HttpGet("settings")]
    [RequirePermission(Permissions.SettingsManage, Permissions.FiscalUse, Permissions.PosUse)]
    public async Task<ActionResult> GetSettings()
    {
        var s = await prro.GetSettingsAsync();
        return Ok(MaskSecrets(s));
    }

    [HttpPut("settings")]
    [RequirePermission(Permissions.SettingsManage)]
    public async Task<ActionResult> SaveSettings([FromBody] PrroSettings settings)
    {
        // Keep existing secrets when UI sends mask / empty (do not wipe LicenseKey/PIN by accident).
        var current = await prro.GetSettingsAsync();
        if (IsMaskedOrEmpty(settings.LicenseKey))
            settings.LicenseKey = current.LicenseKey;
        if (IsMaskedOrEmpty(settings.CashierPin))
            settings.CashierPin = current.CashierPin;
        var saved = await prro.SaveSettingsAsync(settings);
        await audit.LogAsync(UserId(), "prro.settings", "PrroSettings", saved.Id.ToString(),
            $"provider={saved.Provider};live={saved.LiveMode};block={saved.BlockSaleOnFiscalFail}");
        return Ok(MaskSecrets(saved));
    }

    [HttpGet("receipts")]
    [RequirePermission(Permissions.FiscalUse, Permissions.SettingsManage, Permissions.ReportsView)]
    public async Task<ActionResult> Receipts([FromQuery] int take = 50) =>
        Ok(await db.FiscalReceipts.OrderByDescending(r => r.CreatedAt).Take(Math.Clamp(take, 1, 200)).ToListAsync());

    [HttpPost("fiscalize/{documentId:guid}")]
    [RequirePermission(Permissions.FiscalUse, Permissions.PosUse)]
    public async Task<ActionResult> Fiscalize(Guid documentId, [FromQuery] bool isReturn = false)
    {
        var doc = await db.Documents.Include(d => d.Lines).ThenInclude(l => l.Product)
            .FirstOrDefaultAsync(d => d.Id == documentId);
        if (doc is null) return NotFound();
        var fr = await prro.TryFiscalizeAsync(doc, isReturn);
        await db.SaveChangesAsync();
        await audit.LogAsync(UserId(), "prro.fiscalize", "Document", doc.Id.ToString(),
            $"status={fr?.Status};return={isReturn}");
        if (fr is null)
            return Ok(new { message = "пРРО вимкнено або auto-fiscalize off", fiscalStatus = doc.FiscalStatus });
        if (fr.Status == SoftForTorg.Shared.FiscalStatus.Failed)
            return BadRequest(new
            {
                message = fr.Error ?? "Фіскалізація не вдалася",
                fiscalStatus = fr.Status,
                receipt = fr
            });
        return Ok(fr);
    }

    private static bool IsMaskedOrEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) || value == SecretMask || value.All(c => c == '*');

    private static object MaskSecrets(PrroSettings s) => new
    {
        s.Id,
        s.Enabled,
        s.Provider,
        licenseKey = string.IsNullOrEmpty(s.LicenseKey) ? "" : SecretMask,
        hasLicenseKey = !string.IsNullOrEmpty(s.LicenseKey),
        s.CashierName,
        s.PointName,
        s.AutoFiscalizeSales,
        s.BonusPercent,
        s.ApiBaseUrl,
        s.LiveMode,
        s.BlockSaleOnFiscalFail,
        cashierPin = string.IsNullOrEmpty(s.CashierPin) ? "" : SecretMask,
        hasCashierPin = !string.IsNullOrEmpty(s.CashierPin),
        s.CashierLogin
    };
}
