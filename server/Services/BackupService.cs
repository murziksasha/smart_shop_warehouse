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

    /// <summary>Wave 44: end-of-day backup (prefix day-YYYYMMDD).</summary>
    public Task<BackupInfo> CreateDayAsync() =>
        CreateInternalAsync($"day-{DateTime.Now:yyyyMMdd}");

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
    public static string? SanitizeFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        var trimmed = fileName.Trim();
        if (trimmed.Contains("..", StringComparison.Ordinal)) return null;
        // Only basename; reject path segments and traversal
        var name = Path.GetFileName(trimmed);
        if (string.IsNullOrWhiteSpace(name)
            || name is "." or ".."
            || name.Contains(';')
            || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || !name.EndsWith(".db", StringComparison.OrdinalIgnoreCase))
            return null;
        return name;
    }

    private string? ResolveBackupFile(string? fileName)
    {
        var safe = SanitizeFileName(fileName);
        if (safe is null) return null;
        var root = Path.GetFullPath(BackupDir)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var path = Path.GetFullPath(Path.Combine(root, safe));
        var prefix = root + Path.DirectorySeparatorChar;
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return null;
        return path;
    }

    public async Task<(bool Ok, string Message)> VerifyAsync(string fileName)
    {
        var path = ResolveBackupFile(fileName);
        if (path is null)
            return (false, "Некоректна назва");
        if (!File.Exists(path))
            return (false, "Файл не знайдено");
        try
        {
            var cs = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
            {
                DataSource = path,
                Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly
            }.ToString();
            await using var conn = new Microsoft.Data.Sqlite.SqliteConnection(cs);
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
        var safe = SanitizeFileName(fileName)
            ?? throw new InvalidOperationException("Некоректна назва файлу.");

        var verify = await VerifyAsync(safe);
        if (!verify.Ok)
            throw new InvalidOperationException($"Бекап пошкоджений: {verify.Message}");

        var src = ResolveBackupFile(safe)
            ?? throw new InvalidOperationException("Некоректна назва файлу.");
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

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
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
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        log.LogWarning("Database restored from {File}. Restart recommended.", safe);
    }

    public string GetBackupPath(string fileName) =>
        ResolveBackupFile(fileName) ?? throw new InvalidOperationException("Некоректна назва файлу.");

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
