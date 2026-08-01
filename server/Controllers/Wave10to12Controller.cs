using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

[ApiController]
[Authorize]
[Route("api")]
public class Wave10to12Controller(
    UpdateCheckService updates,
    MultiStoreSyncService sync,
    IntegrityService integrity,
    SoftDeleteService softDelete,
    DiagnosticsService diagnostics,
    SalesByCashierService cashierSales,
    ReleaseNotesService releaseNotes,
    IHttpClientFactory http,
    IConfiguration config) : ControllerBase
{
    private Guid UserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }

    // ── Wave 10 ──
    [HttpGet("system/updates")]
    public async Task<ActionResult> CheckUpdates() => Ok(await updates.CheckAsync());

    [HttpGet("system/release-notes")]
    [AllowAnonymous]
    public ActionResult ReleaseNotes() => Ok(releaseNotes.Notes());

    /// <summary>Статус «tray»: API + agent одним запитом.</summary>
    [HttpGet("system/tray-status")]
    [AllowAnonymous]
    public async Task<ActionResult> TrayStatus()
    {
        var api = new
        {
            status = "ok",
            version = HealthControllerVersion.Current,
            wave = 13,
            utc = DateTime.UtcNow
        };
        object agent;
        try
        {
            var url = (config["HardwareAgent:Url"] ?? config["Hardware:AgentUrl"] ?? "http://127.0.0.1:5088").TrimEnd('/') + "/health";
            var client = http.CreateClient("agent");
            client.Timeout = TimeSpan.FromSeconds(2);
            var res = await client.GetAsync(url);
            var body = await res.Content.ReadAsStringAsync();
            agent = res.IsSuccessStatusCode
                ? JsonSerializer.Deserialize<object>(body) ?? new { status = "ok" }
                : new { status = "error", code = (int)res.StatusCode };
        }
        catch (Exception ex)
        {
            agent = new { status = "offline", error = ex.Message };
        }
        return Ok(new { api, agent, combined = "ok" });
    }

    [HttpGet("sync/catalog/export")]
    [RequirePermission(Permissions.ProductsView, Permissions.SettingsManage)]
    public async Task<ActionResult> ExportCatalog() => Ok(await sync.ExportCatalogAsync());

    [HttpGet("sync/stock/export")]
    [RequirePermission(Permissions.WarehouseView)]
    public async Task<ActionResult> ExportStock([FromQuery] Guid warehouseId) =>
        Ok(await sync.ExportStockAsync(warehouseId));

    [HttpPost("sync/catalog/import")]
    [RequirePermission(Permissions.ProductsEdit)]
    public async Task<ActionResult> ImportCatalog([FromBody] JsonElement body, [FromQuery] bool updateExisting = true)
    {
        try { return Ok(await sync.ImportCatalogAsync(body, UserId(), updateExisting)); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    // ── Wave 11 ──
    [HttpGet("system/integrity")]
    [RequirePermission(Permissions.SettingsManage, Permissions.ReportsView)]
    public async Task<ActionResult> Integrity() => Ok(await integrity.RunAsync());

    [HttpPost("products/{id:guid}/archive")]
    [RequirePermission(Permissions.ProductsEdit)]
    public async Task<ActionResult> ArchiveProduct(Guid id)
    {
        try { return Ok(await softDelete.ArchiveProductAsync(id, UserId())); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("products/{id:guid}/restore")]
    [RequirePermission(Permissions.ProductsEdit)]
    public async Task<ActionResult> RestoreProduct(Guid id)
    {
        try { return Ok(await softDelete.RestoreProductAsync(id, UserId())); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("products/archived")]
    [RequirePermission(Permissions.ProductsView)]
    public async Task<ActionResult> ArchivedProducts() => Ok(await softDelete.ListArchivedAsync());

    [HttpGet("reports/sales-by-cashier")]
    [RequirePermission(Permissions.ReportsView)]
    public async Task<ActionResult> SalesByCashier([FromQuery] DateTime? from, [FromQuery] DateTime? to) =>
        Ok(await cashierSales.ReportAsync(from, to));

    // ── Wave 12 ──
    [HttpGet("system/diagnostics")]
    [RequirePermission(Permissions.SettingsManage)]
    public async Task<ActionResult> Diagnostics() => Ok(await diagnostics.FullAsync());

    [HttpPost("system/vacuum")]
    [RequirePermission(Permissions.BackupManage)]
    public async Task<ActionResult> Vacuum() => Ok(await diagnostics.VacuumSqliteAsync());

    [HttpGet("system/about")]
    [AllowAnonymous]
    public ActionResult About() => Ok(new
    {
        product = "Торг Софт (SoftForTorg)",
        version = HealthControllerVersion.Current,
        wave = 12,
        edition = "Ultra core + options",
        locale = "uk-UA",
        stack = new[] { "ASP.NET Core 8", "React", "SQLite/PostgreSQL", "Hardware Agent" },
        license = "Private / own business",
        docs = new[] { "/docs/user-guide-ua.md", "/docs/parity-checklist.md" }
    });
}
