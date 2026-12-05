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
        ?? "5.7.0-wave53";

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
            wave = 53,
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
                "block-sale-on-fiscal-fail", "print-retry-message", "pilot-checklist",
                "secret-protect", "token-version", "login-rate-limit", "self-password",
                "onboarding", "csp", "agent-api-key", "wave3-rbac",
                "inline-product-edit", "product-patch", "live-stock", "signalr-client", "e2e-login-pos",
                "partner-patch", "doc-wizard-scan", "reports-period-csv", "recent-nav",
                "stock-min-inline", "stock-limits-patch", "transfer-wizard", "invoice-wizard", "e2e-receipt",
                "ux-design-tokens", "page-header", "empty-state", "combobox", "pos-pay-drawer",
                "workspace-nav", "icon-rail", "command-actions", "datatable-pager", "doc-draft-autosave",
                "mobile-bottom-nav", "brand-white-label", "sparklines", "coach-marks", "print-preview",
                "report-charts", "column-resize-reorder",
                "ui-consistency", "error-panel", "filter-bar",
                "products-page-api", "stock-page-api", "lazy-routes",
                "pos-quick-items", "pos-camera", "pos-return-mode", "pos-denominations",
                "brand-server", "brand-public-get",
                "mobile-inventory-2", "pwa-shell-v3",
                "attention-inbox", "day-wizard-api", "saved-views", "undo-toast", "kpi-deeplink",
                "a11y-focus-trap", "font-scale", "high-contrast", "contextual-f1", "pos-aria-live",
                "local-telemetry", "usage-admin",
                "product-restore-undo", "brand-on-receipt", "company-brand-sync",
                "documents-page-api", "doc-server-draft", "soft-lock-pin", "excel-export",
                "partners-page-api", "sales-by-store", "dashboard-compare", "telemetry-ingest",
                "xlsx-export", "totp-2fa", "schema-v20",
                "2fa-recovery-codes", "xlsx-products", "xlsx-warehouse", "schema-v21",
                "webauthn", "passkeys", "products-export-all", "audit-page-ui", "audit-page-api", "schema-v22",
                "xlsx-import", "supplier-from-low", "documents-bulk-post", "schema-v23",
                "pos-return-by-receipt", "pos-line-discount", "customer-display-live", "pos-quick-server",
                "stock-compare", "transfer-from-compare",
                "session-revoke-ui", "role-templates", "audit-deeplink", "last-login-at",
                "ci-quality", "password-policy-api",
                "partners-xlsx-import", "price-list-import", "product-duplicate",
                "pos-recent-sales", "ops-attention", "deeplink-products-docs",
                "notif-inbox", "notif-page-api", "document-drawer", "document-summary",
                "labels-preview", "labels-copies", "zpl-download", "inv-auto-flush",
                "partners-export-all", "day-checklist", "palette-actions-v2", "pos-close-confirm",
                "sales-by-hour", "search-boost", "open-shifts-list", "partner-get-by-id",
                "dash-quick-actions", "pos-shift-report-ui",
                "stock-by-product", "held-clear-all", "pos-cart-stock", "report-period-presets",
                "palette-recent", "customer-display-toggle",
                "documents-q-search", "backup-day", "sequences-status",
                "pos-overstock-warn", "doc-print-preview", "pos-station-chip",
                "documents-bulk-cancel", "resolve-scan", "scale-barcode",
                "partner-balance-one", "audit-export-filters",
                "pos-last-sale", "pos-sale-comment", "low-stock-digest",
                "documents-export-csv", "pos-pin-quick",
                "shift-live-summary", "document-clone", "product-sales-history",
                "pos-cash-move", "product-price-history-ui",
                "stock-batch", "held-rename", "partner-quick-create",
                "movements-export-csv", "pos-qty-star",
                "gift-cert-lookup", "search-rich", "shift-note",
                "top-products-today", "pos-gift-preview",
                "bulk-print-receipts", "shift-close-pack", "margin-today",
                "pos-cart-margin", "wave50-milestone",
                "pos-promos", "promo-apply", "dead-stock",
                "barcode-check", "offline-stats",
                "stock-by-type", "receipt-share-text", "pos-favorites-user",
                "ops-snapshot",
                "period-status", "return-reasons", "supplier-payables",
                "sales-wow", "return-reason-comment"
            }
        });
    }

    [HttpGet("ready")]
    [AllowAnonymous]
    public async Task<ActionResult> Ready()
    {
        if (!await db.Database.CanConnectAsync())
            return StatusCode(503, new { status = "not_ready" });
        return Ok(new { status = "ready", version = AppVersion, wave = 53 });
    }
}
