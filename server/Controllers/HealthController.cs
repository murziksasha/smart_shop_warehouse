using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Services;

namespace SoftForTorg.Server.Controllers;

[ApiController]
[Route("api/health")]
public class HealthController(AppDbContext db, IConfiguration config) : ControllerBase
{
    public static readonly string AppVersion =
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "2.7.0-wave19";

    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult> Get()
    {
        HealthControllerVersion.Current = AppVersion;
        var canConnect = await db.Database.CanConnectAsync();
        var provider = config["Database:Provider"] ?? "Sqlite";
        string? schema = null;
        try
        {
            schema = await db.SchemaMeta.AsNoTracking()
                .Where(s => s.Key == "version")
                .Select(s => s.Value)
                .FirstOrDefaultAsync();
        }
        catch { /* pre-schema */ }

        return Ok(new
        {
            status = canConnect ? "ok" : "degraded",
            app = "SoftForTorg",
            version = AppVersion,
            wave = 19,
            schemaVersion = schema,
            utc = DateTime.UtcNow,
            database = canConnect ? "connected" : "unavailable",
            provider,
            stockAllowNegative = string.Equals(config["Stock:AllowNegative"], "true", StringComparison.OrdinalIgnoreCase),
            features = new[]
            {
                "storno", "rbac", "hybrid-offline", "signalr", "bulk-reprice", "ean13",
                "partner-balances", "price-history", "auto-backup", "supplier-orders", "day-close",
                "schema-upgrade", "checkbox-live", "com-scales", "checkbox-signin", "cas-scales",
                "windows-service", "update-check", "multi-store-sync", "integrity", "soft-delete",
                "diagnostics", "sales-by-cashier", "vacuum", "medoc-export", "cashier-stations", "zpl-labels",
                "pre-upgrade-backup", "restore-verify", "negative-stock-block", "checkbox-shift", "winspool-print",
                "held-receipts", "cashbook", "settlements", "distribute", "serial-on-sale", "role-home", "pos-fullscreen",
                "np-live-ttn", "inventory-variance", "prom-import-polish",
                "shop-ready-polish", "role-nav", "day-wizard", "pos-error-sound", "checkbox-friendly-errors",
                "block-sale-on-fiscal-fail", "print-retry-message", "pilot-checklist"
            }
        });
    }

    [HttpGet("ready")]
    [AllowAnonymous]
    public async Task<ActionResult> Ready()
    {
        if (!await db.Database.CanConnectAsync())
            return StatusCode(503, new { status = "not_ready" });
        return Ok(new { status = "ready", version = AppVersion, wave = 19 });
    }
}
