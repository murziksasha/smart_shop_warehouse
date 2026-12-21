using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SoftForTorg.Agent.Devices;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSingleton<DeviceRegistry>();
builder.Services.AddHostedService<HardwareAgentHost>();
builder.Services.AddWindowsService(o => o.ServiceName = "SoftForTorg.Agent");

var host = builder.Build();
await host.RunAsync();

public sealed class HardwareAgentHost(
    ILogger<HardwareAgentHost> log,
    IConfiguration config,
    DeviceRegistry devices) : IHostedService
{
    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private readonly int _port = config.GetValue("Agent:Port", 5088);

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _listener = new HttpListener();
        _listener.Prefixes.Add($"http://127.0.0.1:{_port}/");
        _listener.Start();
        _loop = Task.Run(() => ListenLoop(_cts.Token));
        log.LogInformation("SoftForTorg Hardware Agent on http://127.0.0.1:{Port} (wave13 drivers)", _port);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _cts?.Cancel();
        _listener?.Stop();
        if (_loop is not null)
            await _loop.ConfigureAwait(false);
    }

    private async Task ListenLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener is { IsListening: true })
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync().WaitAsync(ct); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Listener error");
                continue;
            }

            _ = Task.Run(() => Handle(ctx), ct);
        }
    }

    private async Task Handle(HttpListenerContext ctx)
    {
        try
        {
            var path = ctx.Request.Url?.AbsolutePath.TrimEnd('/').ToLowerInvariant() ?? "";
            var origin = ctx.Request.Headers["Origin"];
            var allowedOrigins = config.GetSection("Agent:AllowedOrigins").Get<string[]>()
                ?? ["http://127.0.0.1:5080", "http://localhost:5080", "http://127.0.0.1:5173", "http://localhost:5173"];
            if (!string.IsNullOrWhiteSpace(origin)
                && allowedOrigins.Any(o => string.Equals(o.TrimEnd('/'), origin.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)))
            {
                ctx.Response.Headers.Add("Access-Control-Allow-Origin", origin);
                ctx.Response.Headers.Add("Vary", "Origin");
                ctx.Response.Headers.Add("Access-Control-Allow-Headers", "Content-Type, X-Agent-Key, Authorization");
                ctx.Response.Headers.Add("Access-Control-Allow-Methods", "GET,POST,OPTIONS");
            }

            if (ctx.Request.HttpMethod == "OPTIONS")
            {
                ctx.Response.StatusCode = 204;
                ctx.Response.Close();
                return;
            }

            // Optional shared secret (loopback-only by default; key still blocks other local processes)
            var configuredKey = config["Agent:ApiKey"];
            if (!string.IsNullOrWhiteSpace(configuredKey)
                && path is not "" and not "/health")
            {
                var provided = ctx.Request.Headers["X-Agent-Key"]
                               ?? ctx.Request.Headers["Authorization"]?.Replace("Bearer ", "", StringComparison.OrdinalIgnoreCase)
                               ?? "";
                var a = Encoding.UTF8.GetBytes(provided);
                var b = Encoding.UTF8.GetBytes(configuredKey);
                if (a.Length != b.Length || !CryptographicOperations.FixedTimeEquals(a, b))
                {
                    await WriteJson(ctx, 401, new { status = "unauthorized", message = "Invalid or missing X-Agent-Key" });
                    return;
                }
            }

            const int MaxAgentBodyBytes = 1024 * 1024;
            if (ctx.Request.ContentLength64 > MaxAgentBodyBytes)
            {
                await WriteJson(ctx, 413, new { status = "too_large", message = "Request body too large" });
                return;
            }
            var raw = await ReadBoundedAsync(ctx.Request.InputStream, ctx.Request.ContentEncoding ?? Encoding.UTF8, MaxAgentBodyBytes);

            object body;
            int status = 200;

            switch (path)
            {
                case "":
                case "/health":
                    body = new
                    {
                        status = "ok",
                        app = "SoftForTorg.Agent",
                        version = "1.2.0-wave18",
                        drivers = true,
                        authRequired = !string.IsNullOrWhiteSpace(configuredKey),
                        devices = new[]
                        {
                            new { type = "receipt_printer", status = "ready", name = devices.Receipt.Name },
                            new { type = "label_printer", status = "ready", name = devices.Labels.Name },
                            new { type = "scales", status = "ready", name = devices.Scales.Name },
                            new { type = "bank_terminal", status = "ready", name = devices.Terminal.Name },
                            new { type = "customer_display", status = "ready", name = devices.Display.Name }
                        }
                    };
                    break;

                case "/print/receipt":
                {
                    var text = ExtractText(raw);
                    var r = await devices.Receipt.PrintAsync(text);
                    body = new { status = r.Status, mode = r.Mode, file = r.File, bytes = r.Bytes };
                    break;
                }

                case "/print/labels":
                {
                    var labels = ExtractLabels(raw);
                    var r = await devices.Labels.PrintAsync(labels);
                    body = new { status = r.Status, mode = r.Mode, file = r.File };
                    break;
                }

                case "/print/zpl":
                {
                    var zpl = raw;
                    try
                    {
                        using var doc = JsonDocument.Parse(raw);
                        if (doc.RootElement.TryGetProperty("zpl", out var z))
                            zpl = z.GetString() ?? raw;
                    }
                    catch { /* plain */ }

                    if (devices.Receipt is WindowsRawPrinter win)
                    {
                        var r = win.PrintZpl(zpl);
                        body = new { status = r.Status, mode = r.Mode, file = r.File, bytes = r.Bytes };
                    }
                    else
                    {
                        var dir = Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                            "SoftForTorg", "print-spool");
                        Directory.CreateDirectory(dir);
                        var file = Path.Combine(dir, $"zpl-{DateTime.Now:yyyyMMdd-HHmmss-fff}.zpl");
                        await File.WriteAllTextAsync(file, zpl, Encoding.UTF8);
                        log.LogInformation("ZPL spooled: {File}", file);
                        body = new { status = "queued", mode = "zpl-file", file, bytes = Encoding.UTF8.GetByteCount(zpl) };
                    }
                    break;
                }

                case "/scales/weight":
                {
                    var w = await devices.Scales.ReadAsync();
                    body = new { status = "ok", kg = w.Kg, stable = w.Stable, unit = w.Unit, driver = devices.Scales.Name };
                    break;
                }

                case "/terminal/pay":
                {
                    decimal amount = 0;
                    try
                    {
                        using var doc = JsonDocument.Parse(raw);
                        if (doc.RootElement.TryGetProperty("amount", out var a))
                            amount = a.GetDecimal();
                    }
                    catch { /* ignore */ }
                    var pay = await devices.Terminal.PayAsync(amount);
                    body = new
                    {
                        status = pay.Status,
                        amount = pay.Amount,
                        rrn = pay.Rrn,
                        authCode = pay.AuthCode,
                        cardMask = pay.CardMask,
                        mode = pay.Mode
                    };
                    break;
                }

                case "/display":
                    await devices.Display.ShowAsync(raw);
                    body = new { status = "ok" };
                    break;

                case "/devices":
                    body = devices.Describe();
                    break;

                default:
                    status = 404;
                    body = new { status = "not_found", path };
                    break;
            }

            await WriteJson(ctx, status, body);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Request failed");
            try { await WriteJson(ctx, 500, new { status = "error", message = ex.Message }); }
            catch { /* ignore */ }
        }
    }

    private static async Task<string> ReadBoundedAsync(Stream stream, Encoding encoding, int maxBytes)
    {
        using var ms = new MemoryStream();
        var buf = new byte[8192];
        var total = 0;
        int n;
        while ((n = await stream.ReadAsync(buf)) > 0)
        {
            total += n;
            if (total > maxBytes)
                throw new InvalidOperationException("Request body too large");
            ms.Write(buf, 0, n);
        }
        return encoding.GetString(ms.ToArray());
    }

    private static string ExtractText(string raw)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.TryGetProperty("text", out var t))
                return t.GetString() ?? raw;
        }
        catch { /* plain */ }
        return raw;
    }

    private static IEnumerable<string> ExtractLabels(string raw)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.TryGetProperty("texts", out var texts) && texts.ValueKind == JsonValueKind.Array)
            {
                return texts.EnumerateArray().Select(t => t.GetString() ?? "").Where(s => s.Length > 0).ToList();
            }
        }
        catch { /* ignore */ }
        return new[] { raw };
    }

    private static async Task WriteJson(HttpListenerContext ctx, int status, object body)
    {
        var json = JsonSerializer.Serialize(body, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
        var bytes = Encoding.UTF8.GetBytes(json);
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/json; charset=utf-8";
        ctx.Response.ContentLength64 = bytes.Length;
        await ctx.Response.OutputStream.WriteAsync(bytes);
        ctx.Response.Close();
    }
}
