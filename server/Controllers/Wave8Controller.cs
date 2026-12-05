using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

[ApiController]
[Authorize]
[Route("api")]
public class Wave8Controller(AppDbContext db, SchemaUpgradeService schema, IConfiguration config) : ControllerBase
{
    /// <summary>Статус схеми / upgrade (без wipe).</summary>
    [HttpGet("system/schema")]
    [RequirePermission(Permissions.SettingsManage)]
    public async Task<ActionResult> SchemaInfo()
    {
        var version = await db.SchemaMeta.AsNoTracking()
            .Where(s => s.Key == "version")
            .Select(s => s.Value)
            .FirstOrDefaultAsync();
        var tables = new[] { "PriceHistories", "AppSettings", "PrroSettings", "Documents", "Products" };
        var present = new Dictionary<string, bool>();
        var isPg = string.Equals(config["Database:Provider"], "PostgreSQL", StringComparison.OrdinalIgnoreCase);
        foreach (var t in tables)
        {
            try
            {
                var sql = isPg
                    ? $"SELECT 1 FROM \"{t}\" FETCH FIRST 1 ROW ONLY"
                    : $"SELECT 1 FROM \"{t}\" LIMIT 1";
                await db.Database.ExecuteSqlRawAsync(sql);
                present[t] = true;
            }
            catch
            {
                present[t] = false;
            }
        }

        return Ok(new
        {
            target = SchemaUpgradeService.TargetVersion,
            current = version,
            provider = config["Database:Provider"] ?? "Sqlite",
            nonDestructive = true,
            tables = present
        });
    }

    /// <summary>Повторно застосувати idempotent schema upgrade.</summary>
    [HttpPost("system/schema/upgrade")]
    [RequirePermission(Permissions.SettingsManage)]
    public async Task<ActionResult> SchemaUpgrade()
    {
        await schema.UpgradeAsync();
        var version = await db.SchemaMeta.AsNoTracking()
            .Where(s => s.Key == "version")
            .Select(s => s.Value)
            .FirstOrDefaultAsync();
        return Ok(new { ok = true, version, message = "Schema upgrade applied (non-destructive)" });
    }

    /// <summary>Пінг Checkbox: sign-in + /cashier/me (хвиля 9).</summary>
    [HttpPost("prro/checkbox/ping")]
    [RequirePermission(Permissions.SettingsManage, Permissions.FiscalUse)]
    public async Task<ActionResult> CheckboxPing(
        [FromServices] IHttpClientFactory http,
        [FromServices] PrroService prro,
        [FromServices] CheckboxSessionService sessions)
    {
        var s = await prro.GetSettingsAsync();
        if (string.IsNullOrWhiteSpace(s.LicenseKey))
            return BadRequest(new { message = "Checkbox: вкажіть license key у Налаштування → пРРО." });

        if (!s.LiveMode)
            return Ok(new { ok = true, mode = "simulate", message = "Режим Mock/simulate: LiveMode вимкнено — HTTP до Checkbox не викликається. Увімкніть Live mode для бойового/sandbox API." });

        var (ok, token, err, signRaw) = await sessions.EnsureAccessTokenAsync(s);
        if (!ok || string.IsNullOrWhiteSpace(token))
            return Ok(new { ok = false, step = "signin", error = err ?? CheckboxSessionService.MapFriendlyError("signin", 0, signRaw), body = signRaw });

        var baseUrl = (s.ApiBaseUrl ?? "https://api.checkbox.in.ua/api/v1").TrimEnd('/');
        var client = http.CreateClient("checkbox");
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/cashier/me");
            req.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
            using var res = await client.SendAsync(req);
            var body = await res.Content.ReadAsStringAsync();
            return Ok(new
            {
                ok = res.IsSuccessStatusCode,
                step = "cashier/me",
                status = (int)res.StatusCode,
                body = body.Length > 500 ? body[..500] : body
            });
        }
        catch (Exception ex)
        {
            return Ok(new { ok = false, step = "cashier/me", error = ex.Message });
        }
    }

    /// <summary>Примусовий sign-in Checkbox (скидає кеш токена).</summary>
    [HttpPost("prro/checkbox/signin")]
    [RequirePermission(Permissions.SettingsManage, Permissions.FiscalUse)]
    public async Task<ActionResult> CheckboxSignIn(
        [FromServices] PrroService prro,
        [FromServices] CheckboxSessionService sessions)
    {
        var s = await prro.GetSettingsAsync();
        sessions.Invalidate(s);
        var (ok, token, err, raw) = await sessions.EnsureAccessTokenAsync(s);
        return Ok(new
        {
            ok,
            hasToken = !string.IsNullOrWhiteSpace(token),
            error = err,
            body = raw is null ? null : (raw.Length > 400 ? raw[..400] : raw)
        });
    }

    [HttpGet("prro/checkbox/shift")]
    [RequirePermission(Permissions.FiscalUse, Permissions.SettingsManage, Permissions.PosUse)]
    public async Task<ActionResult> CheckboxShiftStatus(
        [FromServices] PrroService prro,
        [FromServices] CheckboxSessionService sessions)
    {
        var s = await prro.GetSettingsAsync();
        if (!s.LiveMode)
            return Ok(new { ok = true, mode = "simulate", status = "N/A" });
        var r = await sessions.GetShiftStatusAsync(s);
        return Ok(new { ok = r.Ok, status = r.Status, shiftId = r.ShiftId, error = r.Error });
    }

    [HttpPost("prro/checkbox/shift/open")]
    [RequirePermission(Permissions.FiscalUse, Permissions.SettingsManage, Permissions.PosUse)]
    public async Task<ActionResult> CheckboxShiftOpen(
        [FromServices] PrroService prro,
        [FromServices] CheckboxSessionService sessions)
    {
        var s = await prro.GetSettingsAsync();
        var (okAuth, token, errAuth, _) = await sessions.EnsureAccessTokenAsync(s);
        if (!okAuth || token is null)
            return BadRequest(new { message = errAuth ?? "Checkbox: не вдалося увійти (sign-in)." });
        var (ok, raw, err) = await sessions.EnsureShiftOpenAsync(s, token);
        return ok
            ? Ok(new { ok = true, message = "Фіскальну зміну Checkbox відкрито (або вже була відкрита).", raw = raw is null ? null : (raw.Length > 300 ? raw[..300] : raw) })
            : BadRequest(new { message = err ?? "Не вдалося відкрити зміну Checkbox.", raw });
    }

    [HttpPost("prro/checkbox/shift/close")]
    [RequirePermission(Permissions.FiscalUse, Permissions.SettingsManage)]
    public async Task<ActionResult> CheckboxShiftClose(
        [FromServices] PrroService prro,
        [FromServices] CheckboxSessionService sessions)
    {
        var s = await prro.GetSettingsAsync();
        var (ok, raw, err) = await sessions.CloseShiftAsync(s);
        return ok
            ? Ok(new { ok = true, message = "Фіскальну зміну Checkbox закрито.", raw = raw is null ? null : (raw.Length > 300 ? raw[..300] : raw) })
            : BadRequest(new { message = err ?? "Не вдалося закрити зміну Checkbox.", raw });
    }
}
