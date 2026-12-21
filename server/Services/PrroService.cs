using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Services;

public interface IPrroProvider
{
    string Name { get; }
    Task<PrroResult> FiscalizeSaleAsync(Document doc, PrroSettings settings);
    Task<PrroResult> FiscalizeReturnAsync(Document doc, PrroSettings settings);
}

public record PrroResult(bool Ok, string? ExternalId, string? FiscalNumber, string? QrUrl, string? Raw, string? Error);

/// <summary>Локальний mock пРРО для dev / до підключення Checkbox/Вчасно.</summary>
public class MockPrroProvider : IPrroProvider
{
    public string Name => "Mock";

    public Task<PrroResult> FiscalizeSaleAsync(Document doc, PrroSettings settings)
    {
        var id = $"MOCK-{Guid.NewGuid():N}"[..20];
        var fiscal = $"{DateTime.UtcNow:yyyyMMddHHmmss}{Random.Shared.Next(100, 999)}";
        var qr = $"https://cabinet.tax.gov.ua/cashregs/check?id={fiscal}&date={DateTime.UtcNow:yyyyMMdd}";
        var raw = JsonSerializer.Serialize(new
        {
            provider = Name,
            type = "sale",
            document = doc.Number,
            total = doc.TotalAmount,
            point = settings.PointName,
            cashier = settings.CashierName
        });
        return Task.FromResult(new PrroResult(true, id, fiscal, qr, raw, null));
    }

    public Task<PrroResult> FiscalizeReturnAsync(Document doc, PrroSettings settings)
    {
        var id = $"MOCK-R-{Guid.NewGuid():N}"[..20];
        var fiscal = $"{DateTime.UtcNow:yyyyMMddHHmmss}{Random.Shared.Next(100, 999)}";
        return Task.FromResult(new PrroResult(true, id, fiscal, null,
            JsonSerializer.Serialize(new { provider = Name, type = "return", document = doc.Number }), null));
    }
}

public class PrroService(
    AppDbContext db,
    IEnumerable<IPrroProvider> providers,
    ILogger<PrroService> log,
    SecretProtector secrets,
    IServiceScopeFactory? scopeFactory = null)
{
    public async Task<PrroSettings> GetSettingsAsync()
    {
        var s = await db.PrroSettings.FirstOrDefaultAsync();
        if (s is null)
        {
            s = new PrroSettings { Enabled = false, Provider = "Mock", BonusPercent = 1, AutoFiscalizeSales = true };
            db.PrroSettings.Add(s);
            await db.SaveChangesAsync();
            return s;
        }
        // Return decrypted secrets for internal use (API layer masks them)
        return DecryptCopy(s);
    }

    public async Task<PrroSettings> SaveSettingsAsync(PrroSettings input)
    {
        var s = await db.PrroSettings.FirstOrDefaultAsync();
        if (s is null)
        {
            input.LicenseKey = secrets.Protect(input.LicenseKey);
            input.CashierPin = secrets.Protect(input.CashierPin);
            db.PrroSettings.Add(input);
            s = input;
        }
        else
        {
            s.Enabled = input.Enabled;
            s.Provider = input.Provider;
            if (!string.IsNullOrEmpty(input.LicenseKey))
                s.LicenseKey = secrets.Protect(input.LicenseKey);
            s.CashierName = input.CashierName;
            s.PointName = input.PointName;
            s.AutoFiscalizeSales = input.AutoFiscalizeSales;
            s.BonusPercent = input.BonusPercent;
            s.ApiBaseUrl = input.ApiBaseUrl;
            s.LiveMode = input.LiveMode;
            if (!string.IsNullOrEmpty(input.CashierPin))
                s.CashierPin = secrets.Protect(input.CashierPin);
            s.CashierLogin = input.CashierLogin;
            s.BlockSaleOnFiscalFail = input.BlockSaleOnFiscalFail;
        }
        await db.SaveChangesAsync();
        return DecryptCopy(s);
    }

    private PrroSettings DecryptCopy(PrroSettings s) => new()
    {
        Id = s.Id,
        Enabled = s.Enabled,
        Provider = s.Provider,
        LicenseKey = secrets.Unprotect(s.LicenseKey) ?? s.LicenseKey,
        CashierName = s.CashierName,
        PointName = s.PointName,
        AutoFiscalizeSales = s.AutoFiscalizeSales,
        BonusPercent = s.BonusPercent,
        ApiBaseUrl = s.ApiBaseUrl,
        LiveMode = s.LiveMode,
        CashierPin = secrets.Unprotect(s.CashierPin) ?? s.CashierPin,
        CashierLogin = s.CashierLogin,
        BlockSaleOnFiscalFail = s.BlockSaleOnFiscalFail
    };

    public async Task<FiscalReceipt?> TryFiscalizeAsync(Document doc, bool isReturn = false)
    {
        var settings = await GetSettingsAsync();
        if (!settings.Enabled || !settings.AutoFiscalizeSales)
        {
            doc.FiscalStatus = FiscalStatus.None;
            return null;
        }

        var provider = providers.FirstOrDefault(p =>
            p.Name.Equals(settings.Provider, StringComparison.OrdinalIgnoreCase))
            ?? providers.First();

        // ensure lines + product names for live fiscal payload
        if (doc.Lines is null || doc.Lines.Count == 0 || doc.Lines.Any(l => l.Product is null))
        {
            await db.Entry(doc).Collection(d => d.Lines).Query().Include(l => l.Product).LoadAsync();
        }

        doc.FiscalStatus = FiscalStatus.Pending;
        PrroResult result;
        try
        {
            result = isReturn
                ? await provider.FiscalizeReturnAsync(doc, settings)
                : await provider.FiscalizeSaleAsync(doc, settings);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "PRRO failed");
            var friendly = CheckboxSessionService.MapFriendlyError(isReturn ? "return" : "sell", 0, ex.Message);
            result = new PrroResult(false, null, null, null, null, friendly);
        }

        var fr = new FiscalReceipt
        {
            DocumentId = doc.Id,
            Status = result.Ok ? FiscalStatus.Fiscalized : FiscalStatus.Failed,
            Provider = provider.Name,
            ExternalId = result.ExternalId,
            FiscalNumber = result.FiscalNumber,
            QrUrl = result.QrUrl,
            RawResponse = result.Raw,
            Error = result.Error
        };
        db.FiscalReceipts.Add(fr);

        doc.FiscalStatus = fr.Status;
        doc.FiscalReceiptId = fr.ExternalId;
        doc.FiscalFiscalNumber = fr.FiscalNumber;
        return fr;
    }

    /// <summary>
    /// Хвиля 19: якщо Live + BlockSaleOnFiscalFail і фіскал Failed — кинути, щоб post-транзакція відкотилась.
    /// </summary>
    public async Task EnsureFiscalOkOrThrowAsync(FiscalReceipt? fr, bool isReturn = false)
    {
        if (fr is null) return;
        if (fr.Status != FiscalStatus.Failed) return;

        var settings = await GetSettingsAsync();
        if (!settings.LiveMode || !settings.BlockSaleOnFiscalFail)
        {
            log.LogWarning(
                "Fiscal failed but sale allowed (LiveMode={Live}, Block={Block}): {Error}",
                settings.LiveMode, settings.BlockSaleOnFiscalFail, fr.Error);
            return;
        }

        var kind = isReturn ? "Повернення" : "Продаж";
        var err = string.IsNullOrWhiteSpace(fr.Error)
            ? "фіскалізація не вдалася (Checkbox)"
            : fr.Error;
        throw new InvalidOperationException(
            $"{kind} скасовано: {err} Виправте пРРО (зміна/логін) і повторіть. Залишок не змінено.");
    }

    public async Task PersistFailedReceiptAfterRollbackAsync(FiscalReceipt? fr)
    {
        if (fr is null || fr.Status != FiscalStatus.Failed || scopeFactory is null) return;
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var freshDb = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            if (!await freshDb.Documents.AnyAsync(d => d.Id == fr.DocumentId)) return;
            freshDb.FiscalReceipts.Add(new FiscalReceipt
            {
                DocumentId = fr.DocumentId,
                Status = fr.Status,
                Provider = fr.Provider,
                ExternalId = fr.ExternalId,
                FiscalNumber = fr.FiscalNumber,
                QrUrl = fr.QrUrl,
                RawResponse = fr.RawResponse,
                Error = fr.Error
            });
            await freshDb.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Could not persist failed fiscal receipt audit row for {DocId}", fr.DocumentId);
        }
    }
}
