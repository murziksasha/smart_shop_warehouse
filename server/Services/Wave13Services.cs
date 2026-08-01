using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;

namespace SoftForTorg.Server.Services;

/// <summary>Хвиля 13: пакет XML для імпорту в МЕДОК / Арт-Звіт (спрощений).</summary>
public class MedocExportService(AppDbContext db, AuditService audit)
{
    public async Task<byte[]> BuildPackageAsync(IEnumerable<Guid>? invoiceIds, string stockForm = "F1", Guid? userId = null)
    {
        var q = db.TaxInvoices.AsNoTracking().Include(t => t.Partner).AsQueryable();
        var ids = invoiceIds?.ToList() ?? [];
        if (ids.Count > 0)
            q = q.Where(t => ids.Contains(t.Id));
        else
            q = q.OrderByDescending(t => t.CreatedAt).Take(50);

        var list = await q.ToListAsync();
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var manifest = new StringBuilder();
            manifest.AppendLine("SoftForTorg МЕДОК export");
            manifest.AppendLine($"Generated: {DateTime.UtcNow:o}");
            manifest.AppendLine($"StockForm: {stockForm}");
            manifest.AppendLine($"Count: {list.Count}");
            manifest.AppendLine();

            var i = 0;
            foreach (var ti in list)
            {
                i++;
                var form = string.Equals(stockForm, "F2", StringComparison.OrdinalIgnoreCase) ? "F2" : "F1";
                var xml = string.IsNullOrWhiteSpace(ti.XmlPayload)
                    ? BuildFallbackXml(ti, form)
                    : EnsureStockForm(ti.XmlPayload!, form);

                var name = $"PN_{ti.Number.Replace("/", "-")}_{i:D3}.xml";
                var entry = zip.CreateEntry(name, CompressionLevel.Fastest);
                await using (var es = entry.Open())
                await using (var sw = new StreamWriter(es, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)))
                    await sw.WriteAsync(xml);

                manifest.AppendLine($"{name};{ti.Number};{ti.TotalWithVat:0.00};{ti.Partner?.Name}");
            }

            var man = zip.CreateEntry("manifest.txt");
            await using (var es = man.Open())
            await using (var sw = new StreamWriter(es, Encoding.UTF8))
                await sw.WriteAsync(manifest.ToString());

            var readme = zip.CreateEntry("README_UA.txt");
            await using (var es = readme.Open())
            await using (var sw = new StreamWriter(es, Encoding.UTF8))
            {
                await sw.WriteAsync(
                    "Пакет податкових накладних SoftForTorg (хвиля 13).\r\n" +
                    "XML — спрощений обмінний формат. Імпорт у МЕДОК/Арт-Звіт може потребувати\r\n" +
                    "мапінгу полів у вашій конфігурації ПЗ. Для live-обміну використовуйте\r\n" +
                    "офіційні схеми ДПС після узгодження з бухгалтером.\r\n");
            }
        }

        if (userId is { } uid)
            await audit.LogAsync(uid, "medoc_export", "TaxInvoice", null, $"count={list.Count};form={stockForm}");

        return ms.ToArray();
    }

    public async Task<object> SetStockFormAsync(Guid id, string form)
    {
        var ti = await db.TaxInvoices.FindAsync(id) ?? throw new InvalidOperationException("ПН не знайдено");
        form = form.Equals("F2", StringComparison.OrdinalIgnoreCase) ? "F2" : "F1";
        ti.IsFiscalStock = form == "F1";
        if (!string.IsNullOrWhiteSpace(ti.XmlPayload))
            ti.XmlPayload = EnsureStockForm(ti.XmlPayload, form);
        await db.SaveChangesAsync();
        return new { ti.Id, ti.Number, form, ti.IsFiscalStock };
    }

    private static string EnsureStockForm(string xml, string form)
    {
        if (xml.Contains("<StockForm>"))
            return System.Text.RegularExpressions.Regex.Replace(xml, @"<StockForm>[^<]*</StockForm>", $"<StockForm>{form}</StockForm>");
        return xml.Replace("</TaxInvoice>", $"  <StockForm>{form}</StockForm>\n</TaxInvoice>");
    }

    private static string BuildFallbackXml(TaxInvoice ti, string form)
    {
        var sb = new StringBuilder();
        sb.AppendLine(@"<?xml version=""1.0"" encoding=""UTF-8""?>");
        sb.AppendLine("<TaxInvoice>");
        sb.AppendLine($"  <Number>{ti.Number}</Number>");
        sb.AppendLine($"  <Date>{ti.InvoiceDate:yyyy-MM-dd}</Date>");
        sb.AppendLine($"  <Partner>{System.Security.SecurityElement.Escape(ti.Partner?.Name ?? "")}</Partner>");
        sb.AppendLine($"  <AmountWithoutVat>{ti.AmountWithoutVat:0.00}</AmountWithoutVat>");
        sb.AppendLine($"  <VatRate>{ti.VatRate:0.##}</VatRate>");
        sb.AppendLine($"  <VatAmount>{ti.VatAmount:0.00}</VatAmount>");
        sb.AppendLine($"  <Total>{ti.TotalWithVat:0.00}</Total>");
        sb.AppendLine($"  <StockForm>{form}</StockForm>");
        sb.AppendLine($"  <Status>{ti.Status}</Status>");
        sb.AppendLine("</TaxInvoice>");
        return sb.ToString();
    }
}

public class CashierStationService(AppDbContext db, AuditService audit)
{
    public async Task<List<CashierStation>> ListAsync() =>
        await db.CashierStations.Include(s => s.AccountingCenter)
            .OrderBy(s => s.Code).ToListAsync();

    public async Task<CashierStation> UpsertAsync(CashierStation input, Guid userId)
    {
        if (string.IsNullOrWhiteSpace(input.Code) || string.IsNullOrWhiteSpace(input.Name))
            throw new InvalidOperationException("Code і Name обов'язкові");

        var existing = await db.CashierStations.FirstOrDefaultAsync(s => s.Code == input.Code.Trim());
        if (existing is null)
        {
            existing = new CashierStation
            {
                Code = input.Code.Trim(),
                Name = input.Name.Trim(),
                AccountingCenterId = input.AccountingCenterId,
                AgentUrl = input.AgentUrl,
                HostName = input.HostName,
                IsActive = input.IsActive
            };
            db.CashierStations.Add(existing);
            await audit.LogAsync(userId, "station_create", "CashierStation", existing.Id.ToString(), existing.Code);
        }
        else
        {
            existing.Name = input.Name.Trim();
            existing.AccountingCenterId = input.AccountingCenterId;
            existing.AgentUrl = input.AgentUrl;
            existing.HostName = input.HostName;
            existing.IsActive = input.IsActive;
            await audit.LogAsync(userId, "station_update", "CashierStation", existing.Id.ToString(), existing.Code);
        }
        await db.SaveChangesAsync();
        return existing;
    }

    public async Task<object> HeartbeatAsync(string code, string? userLogin, string? hostName)
    {
        var s = await db.CashierStations.FirstOrDefaultAsync(x => x.Code == code)
            ?? throw new InvalidOperationException("Станцію не зареєстровано");
        s.LastSeenAt = DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(userLogin)) s.LastUserLogin = userLogin;
        if (!string.IsNullOrWhiteSpace(hostName)) s.HostName = hostName;
        await db.SaveChangesAsync();
        return new { s.Id, s.Code, s.Name, s.LastSeenAt, s.AgentUrl, s.AccountingCenterId };
    }

    public async Task DeleteAsync(Guid id, Guid userId)
    {
        var s = await db.CashierStations.FindAsync(id) ?? throw new InvalidOperationException("Не знайдено");
        s.IsActive = false;
        await db.SaveChangesAsync();
        await audit.LogAsync(userId, "station_disable", "CashierStation", id.ToString(), s.Code);
    }
}

public static class ZplLabelBuilder
{
    /// <summary>ZPL для етикетки 50x30 мм (203 dpi approx).</summary>
    public static string Build(string name, string? barcode, decimal price, string? article, int copies = 1)
    {
        name = Sanitize(name);
        if (name.Length > 28) name = name[..28];
        article = Sanitize(article ?? "");
        barcode = new string((barcode ?? "").Where(char.IsDigit).ToArray());
        if (barcode.Length is < 8 or > 14) barcode = "";

        var sb = new StringBuilder();
        sb.AppendLine("^XA");
        sb.AppendLine($"^PQ{Math.Clamp(copies, 1, 99)}");
        sb.AppendLine("^CF0,24");
        sb.AppendLine($"^FO20,20^FD{name}^FS");
        if (!string.IsNullOrEmpty(article))
            sb.AppendLine($"^FO20,50^FDArt: {article}^FS");
        sb.AppendLine($"^FO20,80^FD{price:0.00} UAH^FS");
        if (!string.IsNullOrEmpty(barcode))
        {
            sb.AppendLine("^BY2,2,60");
            sb.AppendLine($"^FO40,120^BCN,60,Y,N,N^FD{barcode}^FS");
        }
        sb.AppendLine("^XZ");
        return sb.ToString();
    }

    private static string Sanitize(string s) =>
        s.Replace("^", " ").Replace("~", " ").Replace("\\", "/");
}
