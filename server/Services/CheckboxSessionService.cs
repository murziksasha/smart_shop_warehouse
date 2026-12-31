using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using SoftForTorg.Server.Domain;

namespace SoftForTorg.Server.Services;

/// <summary>
/// Хвиля 9: сесія касира Checkbox (signin → access_token cache → shift).
/// </summary>
public class CheckboxSessionService(IHttpClientFactory httpFactory, ILogger<CheckboxSessionService> log)
{
    private readonly ConcurrentDictionary<string, CachedToken> _tokens = new();
    private readonly SemaphoreSlim _gate = new(1, 1);

    private sealed record CachedToken(string AccessToken, DateTime ExpiresUtc);

    public async Task<(bool Ok, string? AccessToken, string? Error, string? Raw)> EnsureAccessTokenAsync(
        PrroSettings settings,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(settings.LicenseKey))
            return (false, null, "Немає license key", null);

        var login = settings.CashierLogin ?? settings.CashierName ?? "";
        var pin = settings.CashierPin ?? "";
        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(pin))
            return (false, null, "Вкажіть логін касира (CashierLogin) і PIN (CashierPin) для sign-in", null);

        var cacheKey = $"{settings.LicenseKey}|{login}";
        if (_tokens.TryGetValue(cacheKey, out var cached) && cached.ExpiresUtc > DateTime.UtcNow.AddMinutes(2))
            return (true, cached.AccessToken, null, null);

        await _gate.WaitAsync(ct);
        try
        {
            if (_tokens.TryGetValue(cacheKey, out cached) && cached.ExpiresUtc > DateTime.UtcNow.AddMinutes(2))
                return (true, cached.AccessToken, null, null);

            var baseUrl = (settings.ApiBaseUrl ?? "https://api.checkbox.in.ua/api/v1").TrimEnd('/');
            var client = httpFactory.CreateClient("checkbox");
            client.DefaultRequestHeaders.Remove("X-Client-Name");
            client.DefaultRequestHeaders.TryAddWithoutValidation("X-Client-Name", "SoftForTorg");
            client.DefaultRequestHeaders.TryAddWithoutValidation("X-Client-Version", "1.5.0");

            var body = new
            {
                login,
                password = pin,
                license_key = settings.LicenseKey
            };

            using var res = await client.PostAsJsonAsync($"{baseUrl}/cashier/signin", body, ct);
            var raw = await res.Content.ReadAsStringAsync(ct);
            if (!res.IsSuccessStatusCode)
            {
                log.LogWarning("Checkbox signin {Status}: {Body}", (int)res.StatusCode, raw);
                return (false, null, MapFriendlyError("signin", (int)res.StatusCode, raw), raw);
            }

            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(raw) ? "{}" : raw);
            var root = doc.RootElement;
            string? token = null;
            if (root.TryGetProperty("access_token", out var at)) token = at.GetString();
            if (token is null && root.TryGetProperty("token", out var t)) token = t.GetString();
            if (string.IsNullOrWhiteSpace(token))
                return (false, null, "Sign-in OK, але access_token відсутній у відповіді", raw);

            // Checkbox tokens often last hours; default 8h unless expires_in present
            var expires = DateTime.UtcNow.AddHours(8);
            if (root.TryGetProperty("expires_in", out var exp) && exp.TryGetInt32(out var sec) && sec > 60)
                expires = DateTime.UtcNow.AddSeconds(sec);

            _tokens[cacheKey] = new CachedToken(token, expires);
            log.LogInformation("Checkbox cashier signed in (login={Login})", login);
            return (true, token, null, raw);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Checkbox signin failed");
            return (false, null, ex.Message, null);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Invalidate(PrroSettings settings)
    {
        var login = settings.CashierLogin ?? settings.CashierName ?? "";
        var key = $"{settings.LicenseKey}|{login}";
        _tokens.TryRemove(key, out _);
    }

    /// <summary>Статус поточної зміни Checkbox.</summary>
    public async Task<(bool Ok, string Status, string? ShiftId, string? Raw, string? Error)> GetShiftStatusAsync(
        PrroSettings settings,
        CancellationToken ct = default)
    {
        var (ok, token, err, _) = await EnsureAccessTokenAsync(settings, ct);
        if (!ok || token is null)
            return (false, "no_auth", null, null, err);

        var baseUrl = (settings.ApiBaseUrl ?? "https://api.checkbox.in.ua/api/v1").TrimEnd('/');
        var client = httpFactory.CreateClient("checkbox");
        try
        {
            using var get = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/shifts");
            get.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
            using var getRes = await client.SendAsync(get, ct);
            var getBody = await getRes.Content.ReadAsStringAsync(ct);
            if (!getRes.IsSuccessStatusCode)
                return (false, "error", null, getBody, MapFriendlyError("shift-status", (int)getRes.StatusCode, getBody));

            string? shiftId = null;
            var status = "CLOSED";
            try
            {
                using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(getBody) ? "[]" : getBody);
                var root = doc.RootElement;
                JsonElement item = default;
                if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0)
                    item = root[0];
                else if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("results", out var res)
                         && res.ValueKind == JsonValueKind.Array && res.GetArrayLength() > 0)
                    item = res[0];
                else if (root.ValueKind == JsonValueKind.Object)
                    item = root;

                if (item.ValueKind == JsonValueKind.Object)
                {
                    if (item.TryGetProperty("id", out var id)) shiftId = id.GetString();
                    if (item.TryGetProperty("status", out var st)) status = st.GetString() ?? status;
                }
            }
            catch { /* parse soft */ }

            if (getBody.Contains("OPENED", StringComparison.OrdinalIgnoreCase))
                status = "OPENED";
            return (true, status, shiftId, getBody, null);
        }
        catch (Exception ex)
        {
            return (false, "error", null, null, ex.Message);
        }
    }

    /// <summary>Відкриття/перевірка зміни на Checkbox.</summary>
    public async Task<(bool Ok, string? Raw, string? Error)> EnsureShiftOpenAsync(
        PrroSettings settings,
        string accessToken,
        CancellationToken ct = default)
    {
        var baseUrl = (settings.ApiBaseUrl ?? "https://api.checkbox.in.ua/api/v1").TrimEnd('/');
        var client = httpFactory.CreateClient("checkbox");
        try
        {
            using var get = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/shifts");
            get.Headers.TryAddWithoutValidation("Authorization", $"Bearer {accessToken}");
            using var getRes = await client.SendAsync(get, ct);
            var getBody = await getRes.Content.ReadAsStringAsync(ct);
            if (getRes.IsSuccessStatusCode && getBody.Contains("OPENED", StringComparison.OrdinalIgnoreCase))
                return (true, getBody, null);

            using var open = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/shifts")
            {
                Content = JsonContent.Create(new { })
            };
            open.Headers.TryAddWithoutValidation("Authorization", $"Bearer {accessToken}");
            using var openRes = await client.SendAsync(open, ct);
            var openBody = await openRes.Content.ReadAsStringAsync(ct);
            if (!openRes.IsSuccessStatusCode)
            {
                log.LogWarning("Checkbox open shift {Status}: {Body}", (int)openRes.StatusCode, openBody);
                var softOk = openRes.StatusCode is System.Net.HttpStatusCode.Conflict
                    || openBody.Contains("already", StringComparison.OrdinalIgnoreCase)
                    || openBody.Contains("OPENED", StringComparison.OrdinalIgnoreCase);
                return (softOk, openBody, softOk ? null : MapFriendlyError("shift-open", (int)openRes.StatusCode, openBody));
            }
            return (true, openBody, null);
        }
        catch (Exception ex)
        {
            return (false, null, ex.Message);
        }
    }

    /// <summary>Закриття зміни Checkbox (Z-звіт на боці провайдера).</summary>
    public async Task<(bool Ok, string? Raw, string? Error)> CloseShiftAsync(
        PrroSettings settings,
        CancellationToken ct = default)
    {
        var (ok, token, err, _) = await EnsureAccessTokenAsync(settings, ct);
        if (!ok || token is null)
            return (false, null, err);

        var status = await GetShiftStatusAsync(settings, ct);
        if (status.Ok && status.Status is "CLOSED" or "CLOSED_AUTO")
            return (true, status.Raw, null);

        var baseUrl = (settings.ApiBaseUrl ?? "https://api.checkbox.in.ua/api/v1").TrimEnd('/');
        var client = httpFactory.CreateClient("checkbox");
        try
        {
            var path = status.ShiftId is { } id
                ? $"{baseUrl}/shifts/{id}/close"
                : $"{baseUrl}/shifts/close";
            using var req = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = JsonContent.Create(new { })
            };
            req.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
            using var res = await client.SendAsync(req, ct);
            var body = await res.Content.ReadAsStringAsync(ct);
            if (!res.IsSuccessStatusCode)
            {
                log.LogWarning("Checkbox close shift {Status}: {Body}", (int)res.StatusCode, body);
                return (false, body, MapFriendlyError("shift-close", (int)res.StatusCode, body));
            }
            return (true, body, null);
        }
        catch (Exception ex)
        {
            return (false, null, MapFriendlyError("shift-close", 0, ex.Message));
        }
    }

    /// <summary>Хвиля 18: зрозумілі українські підказки замість сирого HTTP body.</summary>
    public static string MapFriendlyError(string step, int status, string? body)
    {
        var raw = body ?? "";
        var lower = raw.ToLowerInvariant();

        if (status == 401 || lower.Contains("unauthorized") || lower.Contains("invalid credentials")
            || lower.Contains("wrong password") || lower.Contains("authentication"))
            return "Checkbox: невірний логін/PIN касира або license key. Перевірте Налаштування → пРРО.";

        if (status == 403 || lower.Contains("forbidden") || lower.Contains("license"))
            return "Checkbox: немає доступу (ліцензія/каса). Перевірте license key і чи каса активна в кабінеті Checkbox.";

        if (status == 404)
            return "Checkbox: endpoint не знайдено. Перевірте API base URL (sandbox vs prod).";

        if (status == 409 || lower.Contains("already open") || lower.Contains("already opened"))
            return "Checkbox: зміна вже відкрита — можна продовжувати продажі.";

        if (status == 422 || lower.Contains("shift is not opened") || lower.Contains("no opened shift")
            || lower.Contains("shift closed"))
            return "Checkbox: фіскальна зміна закрита. Відкрийте зміну Checkbox перед продажем.";

        if (status >= 500 || lower.Contains("timeout") || lower.Contains("temporarily"))
            return "Checkbox: сервіс тимчасово недоступний. Спробуйте ще раз через хвилину; продаж можна відкласти (F9).";

        var stepUa = step switch
        {
            "signin" => "вхід касира",
            "shift-status" => "статус зміни",
            "shift-open" => "відкриття зміни",
            "shift-close" => "закриття зміни",
            "sell" => "фіскалізація продажу",
            "return" => "фіскалізація повернення",
            _ => step
        };

        if (status > 0)
            return $"Checkbox ({stepUa}): помилка HTTP {status}. {Truncate(StripJsonNoise(raw), 160)}";
        return $"Checkbox ({stepUa}): {Truncate(StripJsonNoise(raw), 200)}";
    }

    private static string StripJsonNoise(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        // Prefer message field if present
        try
        {
            using var doc = JsonDocument.Parse(s);
            var root = doc.RootElement;
            if (root.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String)
                return m.GetString() ?? s;
            if (root.TryGetProperty("detail", out var d) && d.ValueKind == JsonValueKind.String)
                return d.GetString() ?? s;
            if (root.TryGetProperty("error", out var e))
            {
                if (e.ValueKind == JsonValueKind.String) return e.GetString() ?? s;
                if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("message", out var em))
                    return em.GetString() ?? s;
            }
        }
        catch { /* not json */ }
        return s.Replace("\r", " ").Replace("\n", " ").Trim();
    }

    private static string Truncate(string s, int n) => s.Length <= n ? s : s[..n] + "…";
}
