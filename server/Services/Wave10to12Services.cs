using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Services;

// ─── Wave 10: updates + multi-store catalog/stock package ───

public class UpdateCheckService(IConfiguration config, IHttpClientFactory http, ILogger<UpdateCheckService> log)
{
    public record UpdateInfo(
        string CurrentVersion,
        string? LatestVersion,
        bool UpdateAvailable,
        string? Notes,
        string? DownloadUrl,
        string Channel);

    public async Task<UpdateInfo> CheckAsync()
    {
        var current = HealthControllerVersion.Current;
        var channel = config["Updates:Channel"] ?? "stable";
        var manifestUrl = config["Updates:ManifestUrl"];

        if (string.IsNullOrWhiteSpace(manifestUrl))
        {
            return new UpdateInfo(current, current, false,
                "Manifest URL не налаштовано (Updates:ManifestUrl). Локальний канал.", null, channel);
        }

        try
        {
            var client = http.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(8);
            var json = await client.GetStringAsync(manifestUrl);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var latest = root.TryGetProperty("version", out var v) ? v.GetString() : null;
            var notes = root.TryGetProperty("notes", out var n) ? n.GetString() : null;
            var url = root.TryGetProperty("downloadUrl", out var d) ? d.GetString() : null;
            var available = !string.IsNullOrWhiteSpace(latest)
                            && !string.Equals(latest, current, StringComparison.OrdinalIgnoreCase)
                            && CompareVersions(latest!, current) > 0;
            return new UpdateInfo(current, latest, available, notes, url, channel);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Update check failed");
            return new UpdateInfo(current, null, false, $"Не вдалося перевірити: {ex.Message}", null, channel);
        }
    }

    private static int CompareVersions(string a, string b)
    {
        static int[] Parts(string s)
        {
            s = s.Split('-')[0];
            return s.Split('.').Select(p => int.TryParse(p, out var n) ? n : 0).ToArray();
        }
        var pa = Parts(a);
        var pb = Parts(b);
        for (var i = 0; i < Math.Max(pa.Length, pb.Length); i++)
        {
            var x = i < pa.Length ? pa[i] : 0;
            var y = i < pb.Length ? pb[i] : 0;
            if (x != y) return x.CompareTo(y);
        }
        return 0;
    }
}

/// <summary>Обхідна точка для версії без циклічної залежності контролера.</summary>
public static class HealthControllerVersion
{
    public static string Current { get; set; } = "2.5.0-wave17";
}

public class MultiStoreSyncService(AppDbContext db, AuditService audit)
{
    public async Task<object> ExportCatalogAsync()
    {
        var products = await db.Products.AsNoTracking().Where(p => p.IsActive)
            .Select(p => new
            {
                p.Id, p.Name, p.Article, p.Barcode, p.Unit,
                p.PurchasePrice, p.RetailPrice, p.WholesalePrice, p.IsService, p.ProductTypeId
            }).ToListAsync();
        var types = await db.ProductTypes.AsNoTracking().Where(t => t.IsActive)
            .Select(t => new { t.Id, t.Name }).ToListAsync();
        var partners = await db.Partners.AsNoTracking().Where(p => p.IsActive)
            .Select(p => new { p.Id, p.Name, p.Kind, p.Phone, p.DiscountPercent, p.UseWholesale }).ToListAsync();
        return new
        {
            exportedAt = DateTime.UtcNow,
            format = "softfortorg-catalog-v1",
            types,
            products,
            partners
        };
    }

    public async Task<object> ExportStockAsync(Guid warehouseId)
    {
        var rows = await db.StockBalances.AsNoTracking()
            .Where(b => b.WarehouseId == warehouseId)
            .Join(db.Products, b => b.ProductId, p => p.Id, (b, p) => new
            {
                p.Barcode,
                p.Article,
                p.Name,
                b.Quantity,
                b.ReservedQuantity,
                b.AvgPurchasePrice
            }).ToListAsync();
        return new
        {
            exportedAt = DateTime.UtcNow,
            format = "softfortorg-stock-v1",
            warehouseId,
            rows
        };
    }

    public async Task<object> ImportCatalogAsync(JsonElement payload, Guid userId, bool updateExisting)
    {
        var created = 0;
        var updated = 0;
        if (payload.TryGetProperty("types", out var types) && types.ValueKind == JsonValueKind.Array)
        {
            foreach (var t in types.EnumerateArray())
            {
                var name = t.GetProperty("name").GetString() ?? t.GetProperty("Name").GetString();
                if (string.IsNullOrWhiteSpace(name)) continue;
                if (!await db.ProductTypes.AnyAsync(x => x.Name == name))
                {
                    db.ProductTypes.Add(new ProductType { Name = name.Trim() });
                    created++;
                }
            }
            await db.SaveChangesAsync();
        }

        if (payload.TryGetProperty("products", out var products) && products.ValueKind == JsonValueKind.Array)
        {
            foreach (var p in products.EnumerateArray())
            {
                var barcode = GetStr(p, "barcode") ?? GetStr(p, "Barcode");
                var name = GetStr(p, "name") ?? GetStr(p, "Name") ?? "";
                if (string.IsNullOrWhiteSpace(name)) continue;
                Product? existing = null;
                if (!string.IsNullOrWhiteSpace(barcode))
                    existing = await db.Products.FirstOrDefaultAsync(x => x.Barcode == barcode);
                if (existing is null && updateExisting)
                {
                    var article = GetStr(p, "article") ?? GetStr(p, "Article");
                    if (!string.IsNullOrWhiteSpace(article))
                        existing = await db.Products.FirstOrDefaultAsync(x => x.Article == article);
                }

                if (existing is null)
                {
                    db.Products.Add(new Product
                    {
                        Name = name.Trim(),
                        Barcode = barcode,
                        Article = GetStr(p, "article") ?? GetStr(p, "Article"),
                        Unit = GetStr(p, "unit") ?? GetStr(p, "Unit") ?? "шт",
                        PurchasePrice = GetDec(p, "purchasePrice", "PurchasePrice"),
                        RetailPrice = GetDec(p, "retailPrice", "RetailPrice"),
                        WholesalePrice = GetDecN(p, "wholesalePrice", "WholesalePrice"),
                        IsService = GetBool(p, "isService", "IsService")
                    });
                    created++;
                }
                else if (updateExisting)
                {
                    existing.Name = name.Trim();
                    existing.PurchasePrice = GetDec(p, "purchasePrice", "PurchasePrice", existing.PurchasePrice);
                    existing.RetailPrice = GetDec(p, "retailPrice", "RetailPrice", existing.RetailPrice);
                    existing.WholesalePrice = GetDecN(p, "wholesalePrice", "WholesalePrice") ?? existing.WholesalePrice;
                    existing.UpdatedAt = DateTime.UtcNow;
                    updated++;
                }
            }
            await db.SaveChangesAsync();
        }

        await audit.LogAsync(userId, "import_catalog", "Product", null, $"created={created};updated={updated}");
        return new { created, updated };
    }

    private static string? GetStr(JsonElement e, string a) =>
        e.TryGetProperty(a, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

    private static decimal GetDec(JsonElement e, string a, string b, decimal fallback = 0)
    {
        if (e.TryGetProperty(a, out var p) && p.TryGetDecimal(out var d)) return d;
        if (e.TryGetProperty(b, out var q) && q.TryGetDecimal(out var d2)) return d2;
        return fallback;
    }

    private static decimal? GetDecN(JsonElement e, string a, string b)
    {
        if (e.TryGetProperty(a, out var p) && p.ValueKind != JsonValueKind.Null && p.TryGetDecimal(out var d)) return d;
        if (e.TryGetProperty(b, out var q) && q.ValueKind != JsonValueKind.Null && q.TryGetDecimal(out var d2)) return d2;
        return null;
    }

    private static bool GetBool(JsonElement e, string a, string b)
    {
        if (e.TryGetProperty(a, out var p) && p.ValueKind is JsonValueKind.True or JsonValueKind.False) return p.GetBoolean();
        if (e.TryGetProperty(b, out var q) && q.ValueKind is JsonValueKind.True or JsonValueKind.False) return q.GetBoolean();
        return false;
    }
}

// ─── Wave 11: integrity + soft-delete + reports ───

public class IntegrityService(AppDbContext db)
{
    public record Issue(string Severity, string Kind, string Message);

    public async Task<object> RunAsync()
    {
        var issues = new List<Issue>();
        var negatives = await db.StockBalances.AsNoTracking()
            .Where(b => b.Quantity < 0)
            .Join(db.Products, b => b.ProductId, p => p.Id, (b, p) => new { p.Name, p.Barcode, b.Quantity, b.WarehouseId })
            .Take(50).ToListAsync();
        foreach (var n in negatives)
            issues.Add(new Issue("error", "negative_stock", $"{n.Name}: {n.Quantity}"));

        var orphanMoves = await db.StockMovements.AsNoTracking()
            .Where(m => !db.Products.Any(p => p.Id == m.ProductId))
            .CountAsync();
        if (orphanMoves > 0)
            issues.Add(new Issue("error", "orphan_movements", $"Рухів без товару: {orphanMoves}"));

        var dupBarcodes = await db.Products.AsNoTracking()
            .Where(p => p.IsActive && p.Barcode != null && p.Barcode != "")
            .GroupBy(p => p.Barcode!)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .Take(20)
            .ToListAsync();
        foreach (var b in dupBarcodes)
            issues.Add(new Issue("warn", "dup_barcode", b));

        var zeroPrice = await db.Products.AsNoTracking()
            .CountAsync(p => p.IsActive && !p.IsService && p.RetailPrice <= 0);
        if (zeroPrice > 0)
            issues.Add(new Issue("warn", "zero_price", $"Товарів з ціною 0: {zeroPrice}"));

        var openShifts = await db.CashShifts.CountAsync(s => s.IsOpen);
        if (openShifts > 5)
            issues.Add(new Issue("info", "many_open_shifts", $"Відкритих змін: {openShifts}"));

        var draftsOld = await db.Documents.CountAsync(d =>
            d.Status == DocumentStatus.Draft && d.DocumentDate < DateTime.UtcNow.AddDays(-30));
        if (draftsOld > 0)
            issues.Add(new Issue("info", "old_drafts", $"Чернеток старше 30д: {draftsOld}"));

        return new
        {
            checkedAt = DateTime.UtcNow,
            ok = issues.All(i => i.Severity != "error"),
            issueCount = issues.Count,
            issues
        };
    }
}

public class SoftDeleteService(AppDbContext db, AuditService audit)
{
    public async Task<object> ArchiveProductAsync(Guid id, Guid userId)
    {
        var p = await db.Products.FindAsync(id) ?? throw new InvalidOperationException("Товар не знайдено");
        p.IsActive = false;
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await audit.LogAsync(userId, "archive", "Product", id.ToString(), p.Name);
        return new { p.Id, p.Name, archived = true };
    }

    public async Task<object> RestoreProductAsync(Guid id, Guid userId)
    {
        var p = await db.Products.FindAsync(id) ?? throw new InvalidOperationException("Товар не знайдено");
        p.IsActive = true;
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await audit.LogAsync(userId, "restore", "Product", id.ToString(), p.Name);
        return new { p.Id, p.Name, archived = false };
    }

    public async Task<List<object>> ListArchivedAsync()
    {
        var list = await db.Products.AsNoTracking().Where(p => !p.IsActive)
            .OrderBy(p => p.Name)
            .Take(200)
            .Select(p => new { p.Id, p.Name, p.Barcode, p.Article, p.UpdatedAt })
            .ToListAsync();
        return list.Cast<object>().ToList();
    }
}

// ─── Wave 12: diagnostics + vacuum ───

public class DiagnosticsService(
    AppDbContext db,
    IConfiguration config,
    IHttpClientFactory http,
    IntegrityService integrity,
    UpdateCheckService updates)
{
    public async Task<object> FullAsync()
    {
        var integrityReport = await integrity.RunAsync();
        var update = await updates.CheckAsync();
        string agent = "offline";
        try
        {
            var client = http.CreateClient("agent");
            var agentUrl = config["HardwareAgent:Url"] ?? config["Hardware:AgentUrl"] ?? "http://127.0.0.1:5088";
            var res = await client.GetAsync($"{agentUrl.TrimEnd('/')}/health");
            if (res.IsSuccessStatusCode)
            {
                var body = await res.Content.ReadAsStringAsync();
                agent = body.Length > 200 ? body[..200] : body;
            }
        }
        catch (Exception ex) { agent = $"offline: {ex.Message}"; }

        var stats = new
        {
            products = await db.Products.CountAsync(p => p.IsActive),
            archivedProducts = await db.Products.CountAsync(p => !p.IsActive),
            partners = await db.Partners.CountAsync(p => p.IsActive),
            documents = await db.Documents.CountAsync(),
            movements = await db.StockMovements.CountAsync(),
            openShifts = await db.CashShifts.CountAsync(s => s.IsOpen),
            notificationsUnread = await db.Notifications.CountAsync(n => !n.IsRead)
        };

        var disk = new
        {
            dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SoftForTorg"),
            sqlitePath = config["Database:SqlitePath"],
            provider = config["Database:Provider"] ?? "Sqlite"
        };

        return new
        {
            generatedAt = DateTime.UtcNow,
            version = HealthControllerVersion.Current,
            wave = 13,
            stats,
            disk,
            agent,
            update,
            integrity = integrityReport
        };
    }

    public async Task<object> VacuumSqliteAsync()
    {
        var provider = config["Database:Provider"] ?? "Sqlite";
        if (string.Equals(provider, "PostgreSQL", StringComparison.OrdinalIgnoreCase))
            return new { ok = false, message = "VACUUM лише для SQLite" };
        await db.Database.ExecuteSqlRawAsync("VACUUM;");
        return new { ok = true, message = "SQLite VACUUM виконано" };
    }
}

public class SalesByCashierService(AppDbContext db)
{
    public async Task<object> ReportAsync(DateTime? from, DateTime? to)
    {
        var f = (from ?? DateTime.UtcNow.AddDays(-7)).Date;
        var t = (to ?? DateTime.UtcNow).Date.AddDays(1);
        var sales = await db.Documents.AsNoTracking()
            .Where(d => d.Type == DocumentType.Sale && d.Status == DocumentStatus.Posted
                        && d.PostedAt >= f && d.PostedAt < t)
            .Select(d => new { d.PostedByUserId, d.CreatedByUserId, d.TotalAmount, d.PaidCash, d.PaidCard })
            .ToListAsync();

        var userIds = sales.Select(s => s.PostedByUserId ?? s.CreatedByUserId).Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName);

        var rows = sales.GroupBy(s => s.PostedByUserId ?? s.CreatedByUserId)
            .Select(g => new
            {
                userId = g.Key,
                name = users.GetValueOrDefault(g.Key, "?"),
                checks = g.Count(),
                total = g.Sum(x => x.TotalAmount),
                cash = g.Sum(x => x.PaidCash),
                card = g.Sum(x => x.PaidCard)
            })
            .OrderByDescending(r => r.total)
            .ToList();

        return new { from = f, to = t.AddDays(-1), rows };
    }
}

public class ReleaseNotesService
{
    public object Notes() => new
    {
        version = HealthControllerVersion.Current,
        waves = new[]
        {
            new { wave = 10, title = "Updates + multi-store sync", items = new[] { "update check", "catalog/stock export-import", "tray status API" } },
            new { wave = 11, title = "Integrity + archive", items = new[] { "integrity scan", "soft-delete products", "sales by cashier" } },
            new { wave = 12, title = "Release 2.0", items = new[] { "full diagnostics", "sqlite vacuum", "release package script", "about page" } }
        }
    };
}
