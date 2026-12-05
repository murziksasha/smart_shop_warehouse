using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace SoftForTorg.Server.Services;

public record TelemetryInEvent(
    long T,
    string Name,
    string? Path = null,
    double? Ms = null,
    Dictionary<string, JsonElement>? Meta = null
);

public record TelemetryIngestRequest(List<TelemetryInEvent>? Events, string? StationCode = null);

/// <summary>
/// Wave 30: append-only JSONL telemetry under ProgramData (no PII required).
/// </summary>
public class TelemetryIngestService(IConfiguration config, ILogger<TelemetryIngestService> log)
{
    static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = false };

    string RootDir
    {
        get
        {
            var custom = config["Telemetry:Path"];
            if (!string.IsNullOrWhiteSpace(custom)) return custom;
            var baseDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "SoftForTorg",
                "telemetry");
            return baseDir;
        }
    }

    public async Task<object> IngestAsync(TelemetryIngestRequest req, string? userLogin)
    {
        var events = req.Events ?? [];
        if (events.Count == 0) return new { accepted = 0 };
        if (events.Count > 200) events = events.Take(200).ToList();

        Directory.CreateDirectory(RootDir);
        var day = DateTime.UtcNow.ToString("yyyyMMdd");
        var file = Path.Combine(RootDir, $"events-{day}.jsonl");
        var lines = new List<string>(events.Count);
        foreach (var e in events)
        {
            if (string.IsNullOrWhiteSpace(e.Name) || e.Name.Length > 80) continue;
            // strip risky meta keys
            Dictionary<string, object?>? meta = null;
            if (e.Meta is { Count: > 0 })
            {
                meta = new Dictionary<string, object?>();
                foreach (var kv in e.Meta)
                {
                    if (kv.Key.Contains("pass", StringComparison.OrdinalIgnoreCase) ||
                        kv.Key.Contains("token", StringComparison.OrdinalIgnoreCase) ||
                        kv.Key.Contains("secret", StringComparison.OrdinalIgnoreCase))
                        continue;
                    meta[kv.Key] = kv.Value.ValueKind switch
                    {
                        JsonValueKind.String => kv.Value.GetString(),
                        JsonValueKind.Number => kv.Value.TryGetInt64(out var l) ? l : kv.Value.GetDouble(),
                        JsonValueKind.True => true,
                        JsonValueKind.False => false,
                        _ => kv.Value.ToString()
                    };
                }
            }
            var row = new
            {
                t = e.T > 0 ? e.T : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                name = e.Name.Trim(),
                path = e.Path,
                ms = e.Ms,
                meta,
                user = userLogin,
                station = req.StationCode,
                serverAt = DateTime.UtcNow
            };
            lines.Add(JsonSerializer.Serialize(row, JsonOpts));
        }

        if (lines.Count == 0) return new { accepted = 0 };
        await File.AppendAllLinesAsync(file, lines);
        log.LogDebug("Telemetry ingested {N} events → {File}", lines.Count, file);
        return new { accepted = lines.Count, file = Path.GetFileName(file) };
    }

    public object Summary(int maxDays = 3)
    {
        if (!Directory.Exists(RootDir))
            return new { total = 0, files = Array.Empty<object>(), top = Array.Empty<object>() };

        var files = Directory.GetFiles(RootDir, "events-*.jsonl")
            .OrderByDescending(f => f)
            .Take(Math.Clamp(maxDays, 1, 14))
            .ToList();

        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var total = 0;
        foreach (var f in files)
        {
            foreach (var line in File.ReadLines(f))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                total++;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    if (doc.RootElement.TryGetProperty("name", out var n))
                    {
                        var name = n.GetString() ?? "?";
                        counts[name] = counts.GetValueOrDefault(name) + 1;
                    }
                }
                catch
                {
                    /* skip bad line */
                }
            }
        }

        var top = counts.OrderByDescending(kv => kv.Value).Take(20)
            .Select(kv => new { name = kv.Key, count = kv.Value })
            .ToList();

        return new
        {
            total,
            files = files.Select(f => new { name = Path.GetFileName(f), size = new FileInfo(f).Length }),
            top,
            path = RootDir
        };
    }
}
