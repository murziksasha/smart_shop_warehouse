using System.Text;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;

namespace SoftForTorg.Server.Services;

public record ReceiptPrintModel(
    string CompanyName,
    string DocumentNumber,
    DateTime Date,
    string Cashier,
    List<ReceiptLineModel> Lines,
    decimal Total,
    decimal PaidCash,
    decimal PaidCard,
    decimal Change,
    string? Footer
);

public record ReceiptLineModel(string Name, decimal Qty, decimal Price, decimal Amount);

public record LabelPrintModel(string Name, string? Barcode, decimal Price, string? Article);

public class PrintService(AppDbContext db, IConfiguration config)
{
    public async Task<ReceiptPrintModel> BuildReceiptAsync(Guid documentId)
    {
        var doc = await db.Documents
            .Include(d => d.Lines).ThenInclude(l => l.Product)
            .Include(d => d.CreatedByUser)
            .FirstOrDefaultAsync(d => d.Id == documentId)
            ?? throw new InvalidOperationException("Документ не знайдено.");

        var company = await db.Companies.FirstAsync();
        // Wave 29: white-label brand overrides company name on receipt when set
        var brandName = await db.AppSettings.AsNoTracking()
            .Where(s => s.Key == "brand.name")
            .Select(s => s.Value)
            .FirstOrDefaultAsync();
        var shopName = string.IsNullOrWhiteSpace(brandName) ? company.Name : brandName.Trim();
        var paid = doc.PaidCash + doc.PaidCard + doc.PaidBonus + doc.PaidGiftCert;
        var change = Math.Max(0, paid - doc.TotalAmount);

        return new ReceiptPrintModel(
            shopName,
            doc.Number,
            doc.PostedAt ?? doc.DocumentDate,
            doc.CreatedByUser?.DisplayName ?? "",
            doc.Lines.OrderBy(l => l.LineNo).Select(l => new ReceiptLineModel(
                l.Product?.Name ?? "?",
                l.Quantity,
                l.Price,
                l.Amount
            )).ToList(),
            doc.TotalAmount,
            doc.PaidCash,
            doc.PaidCard,
            change,
            "Дякуємо за покупку! (нефіскальний чек)"
        );
    }

    public string FormatReceiptText(ReceiptPrintModel m)
    {
        var sb = new StringBuilder();
        sb.AppendLine(Center(m.CompanyName, 32));
        sb.AppendLine(Center("НЕФІСКАЛЬНИЙ ЧЕК", 32));
        sb.AppendLine(new string('-', 32));
        sb.AppendLine($"№ {m.DocumentNumber}");
        sb.AppendLine(m.Date.ToLocalTime().ToString("dd.MM.yyyy HH:mm"));
        if (!string.IsNullOrEmpty(m.Cashier))
            sb.AppendLine($"Касир: {m.Cashier}");
        sb.AppendLine(new string('-', 32));
        foreach (var l in m.Lines)
        {
            sb.AppendLine(l.Name.Length > 32 ? l.Name[..32] : l.Name);
            sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "  {0:0.###} x {1:0.00} = {2:0.00}", l.Qty, l.Price, l.Amount));
        }
        sb.AppendLine(new string('-', 32));
        sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "РАЗОМ: {0:0.00} грн", m.Total));
        if (m.PaidCash > 0) sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "Готівка: {0:0.00}", m.PaidCash));
        if (m.PaidCard > 0) sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "Картка: {0:0.00}", m.PaidCard));
        if (m.Change > 0) sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "Решта: {0:0.00}", m.Change));
        sb.AppendLine(new string('-', 32));
        if (!string.IsNullOrEmpty(m.Footer))
            sb.AppendLine(Center(m.Footer, 32));
        sb.AppendLine();
        sb.AppendLine();
        sb.AppendLine();
        return sb.ToString();
    }

    /// <summary>Простий ESC/POS: ініціалізація + текст + відріз.</summary>
    public byte[] ToEscPos(string text)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var list = new List<byte>();
        list.AddRange(new byte[] { 0x1B, 0x40 }); // init
        try
        {
            list.AddRange(Encoding.GetEncoding(866).GetBytes(text));
        }
        catch
        {
            list.AddRange(Encoding.UTF8.GetBytes(text));
        }
        list.AddRange(new byte[] { 0x1D, 0x56, 0x00 }); // full cut
        return list.ToArray();
    }

    public async Task<List<LabelPrintModel>> BuildLabelsAsync(IEnumerable<Guid> productIds)
    {
        var ids = productIds.ToList();
        var products = await db.Products.Where(p => ids.Contains(p.Id)).ToListAsync();
        return products.Select(p => new LabelPrintModel(p.Name, p.Barcode, p.RetailPrice, p.Article)).ToList();
    }

    public string FormatLabelText(LabelPrintModel m)
    {
        var sb = new StringBuilder();
        sb.AppendLine(m.Name.Length > 28 ? m.Name[..28] : m.Name);
        if (!string.IsNullOrEmpty(m.Article)) sb.AppendLine($"Арт: {m.Article}");
        sb.AppendLine($"{m.Price:0.00} грн");
        if (!string.IsNullOrEmpty(m.Barcode)) sb.AppendLine(m.Barcode);
        return sb.ToString();
    }

    public string FormatLabelZpl(LabelPrintModel m, int copies = 1) =>
        ZplLabelBuilder.Build(m.Name, m.Barcode, m.Price, m.Article, copies);

    private static string Center(string s, int width)
    {
        if (s.Length >= width) return s[..width];
        var pad = (width - s.Length) / 2;
        return new string(' ', pad) + s;
    }

    public string AgentUrl => config["HardwareAgent:Url"] ?? "http://127.0.0.1:5088";
}
