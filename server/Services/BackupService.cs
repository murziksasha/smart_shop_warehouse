using SoftForTorg.Server.Data;

namespace SoftForTorg.Server.Services;

public record BackupInfo(string FileName, DateTime CreatedAt, long SizeBytes);

public class BackupService(IConfiguration config, ILogger<BackupService> log)
{
    private string DataDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "SoftForTorg");

    private string BackupDir
    {
        get
        {
            var dir = Path.Combine(DataDir, "backups");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    private string ResolveSqlitePath()
    {
        var configured = config["Database:SqlitePath"];
        if (!string.IsNullOrWhiteSpace(configured))
            return Path.GetFullPath(configured);
        return Path.Combine(DataDir, "softfortorg.db");
    }

    public Task<BackupInfo> CreateAsync() => CreateInternalAsync("softfortorg");

    /// <summary>Хвиля 14: бекап перед schema upgrade.</summary>
    public Task<BackupInfo> CreatePreUpgradeAsync() => CreateInternalAsync("pre-upgrade");

    private async Task<BackupInfo> CreateInternalAsync(string prefix)
    {
        var provider = config["Database:Provider"] ?? "Sqlite";
        if (string.Equals(provider, "PostgreSQL", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Бекап PostgreSQL: використовуйте pg_dump. UI-бекап зараз для SQLite.");

        var src = ResolveSqlitePath();
        if (!File.Exists(src))
            throw new InvalidOperationException("Файл бази не знайдено.");

        var name = $"{prefix}-{DateTime.Now:yyyyMMdd-HHmmss}.db";
        var dest = Path.Combine(BackupDir, name);

        await using (var input = File.Open(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        await using (var output = File.Create(dest))
            await input.CopyToAsync(output);

        foreach (var suffix in new[] { "-wal", "-shm" })
        {
            var side = src + suffix;
            if (File.Exists(side))
                File.Copy(side, dest + suffix, true);
        }

        var fi = new FileInfo(dest);
        log.LogInformation("Backup created: {Path}", dest);
        return new BackupInfo(name, fi.CreationTimeUtc, fi.Length);
    }

    /// <summary>Перевірка, що файл — валідний SQLite SoftForTorg.</summary>
    public async Task<(bool Ok, string Message)> VerifyAsync(string fileName)
    {
        if (fileName.Contains("..") || fileName.Contains('/') || fileName.Contains('\\'))
            return (false, "Некоректна назва");
        var path = Path.Combine(BackupDir, fileName);
        if (!File.Exists(path))
            return (false, "Файл не знайдено");
        try
        {
            await using var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path}");
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name IN ('Users','Products','Documents')";
            var found = 0;
            await using (var r = await cmd.ExecuteReaderAsync())
            {
                while (await r.ReadAsync()) found++;
            }
            if (found < 3)
                return (false, $"Неповна схема (знайдено таблиць ядра: {found}/3)");
            return (true, "OK");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public List<BackupInfo> List()
    {
        return Directory.GetFiles(BackupDir, "softfortorg-*.db")
            .Select(f => new FileInfo(f))
            .OrderByDescending(f => f.CreationTimeUtc)
            .Select(f => new BackupInfo(f.Name, f.CreationTimeUtc, f.Length))
            .ToList();
    }

    public async Task RestoreAsync(string fileName)
    {
        if (fileName.Contains("..") || fileName.Contains('/') || fileName.Contains('\\'))
            throw new InvalidOperationException("Некоректна назва файлу.");

        var verify = await VerifyAsync(fileName);
        if (!verify.Ok)
            throw new InvalidOperationException($"Бекап пошкоджений: {verify.Message}");

        var src = Path.Combine(BackupDir, fileName);
        var dest = ResolveSqlitePath();

        // safety snapshot of current DB before overwrite
        try
        {
            if (File.Exists(dest))
            {
                var safety = Path.Combine(BackupDir, $"pre-restore-{DateTime.Now:yyyyMMdd-HHmmss}.db");
                File.Copy(dest, safety, true);
            }
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Could not create pre-restore snapshot");
        }

        await using (var input = File.OpenRead(src))
        await using (var output = File.Create(dest))
            await input.CopyToAsync(output);

        foreach (var suffix in new[] { "-wal", "-shm" })
        {
            var side = src + suffix;
            var destSide = dest + suffix;
            if (File.Exists(side)) File.Copy(side, destSide, true);
            else if (File.Exists(destSide)) File.Delete(destSide);
        }

        log.LogWarning("Database restored from {File}. Restart recommended.", fileName);
    }

    public string GetBackupPath(string fileName) => Path.Combine(BackupDir, fileName);

    public List<BackupInfo> ListAll()
    {
        return Directory.GetFiles(BackupDir, "*.db")
            .Select(f => new FileInfo(f))
            .OrderByDescending(f => f.CreationTimeUtc)
            .Select(f => new BackupInfo(f.Name, f.CreationTimeUtc, f.Length))
            .ToList();
    }

    /// <summary>Видаляє бекапи старші за maxAge (хвиля 7).</summary>
    public int PruneOlderThan(TimeSpan maxAge)
    {
        var cutoff = DateTime.UtcNow - maxAge;
        var removed = 0;
        foreach (var f in Directory.GetFiles(BackupDir, "softfortorg-*.db"))
        {
            var fi = new FileInfo(f);
            if (fi.CreationTimeUtc >= cutoff) continue;
            try
            {
                fi.Delete();
                foreach (var suffix in new[] { "-wal", "-shm" })
                {
                    var side = f + suffix;
                    if (File.Exists(side)) File.Delete(side);
                }
                removed++;
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Failed to prune backup {File}", f);
            }
        }
        if (removed > 0)
            log.LogInformation("Pruned {Count} old backups", removed);
        return removed;
    }
}
