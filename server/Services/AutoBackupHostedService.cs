using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;

namespace SoftForTorg.Server.Services;

/// <summary>Щоденний автобекап SQLite (хвиля 7). Інтервал і увімкнення — AppSettings.</summary>
public sealed class AutoBackupHostedService(
    IServiceScopeFactory scopes,
    ILogger<AutoBackupHostedService> log) : BackgroundService
{
    public const string EnabledKey = "backup.auto.enabled";
    public const string HourKey = "backup.auto.hourUtc";
    public const string KeepKey = "backup.auto.keepDays";
    public const string LastRunKey = "backup.auto.lastRunUtc";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        log.LogInformation("AutoBackup host started (wave 7)");
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await TickAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "AutoBackup tick failed");
            }

            await Task.Delay(TimeSpan.FromMinutes(15), stoppingToken);
        }
    }

    private async Task TickAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var backups = scope.ServiceProvider.GetRequiredService<BackupService>();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();

        if (string.Equals(config["Database:Provider"], "PostgreSQL", StringComparison.OrdinalIgnoreCase))
            return;

        var enabled = await GetBoolAsync(db, EnabledKey, defaultValue: true);
        if (!enabled) return;

        var hour = await GetIntAsync(db, HourKey, defaultValue: 2); // 02:00 UTC
        var now = DateTime.UtcNow;
        if (now.Hour != hour) return;

        var last = await GetStringAsync(db, LastRunKey);
        if (last is not null
            && DateTime.TryParse(last, null, System.Globalization.DateTimeStyles.RoundtripKind, out var lastDt)
            && lastDt.Date == now.Date)
            return;

        try
        {
            var info = await backups.CreateAsync();
            await SetAsync(db, LastRunKey, now.ToString("o"));
            log.LogInformation("Auto-backup created: {File}", info.FileName);

            var keepDays = await GetIntAsync(db, KeepKey, defaultValue: 14);
            backups.PruneOlderThan(TimeSpan.FromDays(keepDays));
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Auto-backup failed");
        }
    }

    public static async Task EnsureDefaultsAsync(AppDbContext db)
    {
        async Task Ensure(string key, string value)
        {
            if (await db.AppSettings.AnyAsync(s => s.Key == key)) return;
            db.AppSettings.Add(new AppSetting { Key = key, Value = value });
        }

        await Ensure(EnabledKey, "true");
        await Ensure(HourKey, "2");
        await Ensure(KeepKey, "14");
        await db.SaveChangesAsync();
    }

    public static async Task<Dictionary<string, string>> GetConfigAsync(AppDbContext db)
    {
        var keys = new[] { EnabledKey, HourKey, KeepKey, LastRunKey };
        var rows = await db.AppSettings.Where(s => keys.Contains(s.Key)).ToListAsync();
        return keys.ToDictionary(k => k, k => rows.FirstOrDefault(r => r.Key == k)?.Value ?? "");
    }

    public static async Task SaveConfigAsync(AppDbContext db, bool enabled, int hourUtc, int keepDays)
    {
        await SetAsync(db, EnabledKey, enabled ? "true" : "false");
        await SetAsync(db, HourKey, Math.Clamp(hourUtc, 0, 23).ToString());
        await SetAsync(db, KeepKey, Math.Clamp(keepDays, 1, 365).ToString());
    }

    private static async Task<bool> GetBoolAsync(AppDbContext db, string key, bool defaultValue)
    {
        var v = await GetStringAsync(db, key);
        if (v is null) return defaultValue;
        return v.Equals("true", StringComparison.OrdinalIgnoreCase) || v == "1";
    }

    private static async Task<int> GetIntAsync(AppDbContext db, string key, int defaultValue)
    {
        var v = await GetStringAsync(db, key);
        return int.TryParse(v, out var n) ? n : defaultValue;
    }

    private static async Task<string?> GetStringAsync(AppDbContext db, string key)
    {
        var row = await db.AppSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key);
        return row?.Value;
    }

    private static async Task SetAsync(AppDbContext db, string key, string value)
    {
        var row = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == key);
        if (row is null)
            db.AppSettings.Add(new AppSetting { Key = key, Value = value });
        else
            row.Value = value;
        await db.SaveChangesAsync();
    }
}
