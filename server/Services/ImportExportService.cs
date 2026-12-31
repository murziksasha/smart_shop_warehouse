using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Services;

public class ImportExportService(AppDbContext db, AuditService audit)
{
    public async Task<string> ExportProductsCsvAsync()
    {
        var products = await db.Products.Include(p => p.ProductType)
            .Where(p => p.IsActive)
            .OrderBy(p => p.Name)
            .ToListAsync();

        var sb = new StringBuilder();
        sb.Append('\uFEFF'); // BOM for Excel
        sb.AppendLine("Barcode;Article;Name;Unit;PurchasePrice;RetailPrice;WholesalePrice;ProductType;IsService");
        foreach (var p in products)
        {
            sb.AppendLine(string.Join(';',
                Csv(p.Barcode),
                Csv(p.Article),
                Csv(p.Name),
                Csv(p.Unit),
                p.PurchasePrice.ToString(CultureInfo.InvariantCulture),
                p.RetailPrice.ToString(CultureInfo.InvariantCulture),
                p.WholesalePrice?.ToString(CultureInfo.InvariantCulture) ?? "",
                Csv(p.ProductType?.Name),
                p.IsService ? "1" : "0"));
        }
        return sb.ToString();
    }

    public async Task<string> ExportPartnersCsvAsync()
    {
        var partners = await db.Partners.Where(p => p.IsActive).OrderBy(p => p.Name).ToListAsync();
        var sb = new StringBuilder();
        sb.Append('\uFEFF');
        sb.AppendLine("Name;Kind;Phone;Email;DiscountCardCode;DiscountPercent;BonusBalance;Address");
        foreach (var p in partners)
        {
            sb.AppendLine(string.Join(';',
                Csv(p.Name),
                (int)p.Kind,
                Csv(p.Phone),
                Csv(p.Email),
                Csv(p.DiscountCardCode),
                p.DiscountPercent.ToString(CultureInfo.InvariantCulture),
                p.BonusBalance.ToString(CultureInfo.InvariantCulture),
                Csv(p.Address)));
        }
        return sb.ToString();
    }

    public async Task<(int created, int updated)> ImportProductsCsvAsync(string csv, Guid userId)
    {
        var lines = SplitCsvLines(csv);
        if (lines.Count < 2) return (0, 0);

        var types = await db.ProductTypes.ToListAsync();
        int created = 0, updated = 0;

        for (var i = 1; i < lines.Count; i++)
        {
            var cols = SplitCsvRow(lines[i]);
            if (cols.Count < 6) continue;

            var barcode = EmptyToNull(cols[0]);
            var article = EmptyToNull(cols[1]);
            var name = cols[2].Trim();
            if (string.IsNullOrWhiteSpace(name)) continue;

            var unit = cols.ElementAtOrDefault(3) is { Length: > 0 } u ? u : "шт";
            var purchase = Math.Max(0m, ParseDec(cols.ElementAtOrDefault(4)));
            var retail = Math.Max(0m, ParseDec(cols.ElementAtOrDefault(5)));
            var wholesaleRaw = ParseDecNullable(cols.ElementAtOrDefault(6));
            var wholesale = wholesaleRaw.HasValue ? Math.Max(0m, wholesaleRaw.Value) : (decimal?)null;
            var typeName = EmptyToNull(cols.ElementAtOrDefault(7));
            var isService = cols.ElementAtOrDefault(8) is "1" or "true" or "TRUE";

            Guid? typeId = null;
            if (!string.IsNullOrEmpty(typeName))
            {
                var t = types.FirstOrDefault(x => x.Name.Equals(typeName, StringComparison.OrdinalIgnoreCase));
                if (t is null)
                {
                    t = new ProductType { Name = typeName };
                    db.ProductTypes.Add(t);
                    types.Add(t);
                }
                typeId = t.Id;
            }

            Product? product = null;
            if (!string.IsNullOrEmpty(barcode))
                product = await db.Products.FirstOrDefaultAsync(p => p.Barcode == barcode);
            if (product is null && !string.IsNullOrEmpty(article))
                product = await db.Products.FirstOrDefaultAsync(p => p.Article == article);

            if (product is null)
            {
                db.Products.Add(new Product
                {
                    Name = name,
                    Article = article,
                    Barcode = barcode ?? GenerateBarcode(),
                    Unit = unit,
                    PurchasePrice = purchase,
                    RetailPrice = retail,
                    WholesalePrice = wholesale,
                    ProductTypeId = typeId,
                    IsService = isService
                });
                created++;
            }
            else
            {
                product.Name = name;
                product.Article = article;
                if (!string.IsNullOrEmpty(barcode)) product.Barcode = barcode;
                product.Unit = unit;
                product.PurchasePrice = purchase;
                product.RetailPrice = retail;
                product.WholesalePrice = wholesale;
                product.ProductTypeId = typeId;
                product.IsService = isService;
                product.UpdatedAt = DateTime.UtcNow;
                updated++;
            }
        }

        await db.SaveChangesAsync();
        await audit.LogAsync(userId, "import", "Product", null, $"created={created};updated={updated}");
        return (created, updated);
    }

    public async Task<(int created, int updated)> ImportPartnersCsvAsync(string csv, Guid userId)
    {
        var lines = SplitCsvLines(csv);
        if (lines.Count < 2) return (0, 0);
        int created = 0, updated = 0;

        for (var i = 1; i < lines.Count; i++)
        {
            var cols = SplitCsvRow(lines[i]);
            if (cols.Count < 1) continue;
            var name = cols[0].Trim();
            if (string.IsNullOrWhiteSpace(name)) continue;

            var kind = int.TryParse(cols.ElementAtOrDefault(1), out var k) && Enum.IsDefined(typeof(PartnerKind), k)
                ? (PartnerKind)k
                : PartnerKind.Customer;
            var phone = EmptyToNull(cols.ElementAtOrDefault(2));
            var email = EmptyToNull(cols.ElementAtOrDefault(3));
            var card = EmptyToNull(cols.ElementAtOrDefault(4));
            var discount = Math.Clamp(ParseDec(cols.ElementAtOrDefault(5)), 0m, 100m);
            var bonus = Math.Max(0m, ParseDec(cols.ElementAtOrDefault(6)));
            var address = EmptyToNull(cols.ElementAtOrDefault(7));

            Partner? partner = null;
            if (!string.IsNullOrEmpty(card))
                partner = await db.Partners.FirstOrDefaultAsync(p => p.DiscountCardCode == card);
            if (partner is null && !string.IsNullOrEmpty(phone))
                partner = await db.Partners.FirstOrDefaultAsync(p => p.Phone == phone);
            if (partner is null)
                partner = await db.Partners.FirstOrDefaultAsync(p => p.Name == name);

            if (partner is null)
            {
                db.Partners.Add(new Partner
                {
                    Name = name,
                    Kind = kind,
                    Phone = phone,
                    Email = email,
                    DiscountCardCode = card,
                    DiscountPercent = discount,
                    BonusBalance = bonus,
                    Address = address
                });
                created++;
            }
            else
            {
                partner.Name = name;
                partner.Kind = kind;
                partner.Phone = phone;
                partner.Email = email;
                partner.DiscountCardCode = card;
                partner.DiscountPercent = discount;
                partner.BonusBalance = bonus;
                partner.Address = address;
                updated++;
            }
        }

        await db.SaveChangesAsync();
        await audit.LogAsync(userId, "import", "Partner", null, $"created={created};updated={updated}");
        return (created, updated);
    }

    private static string Csv(string? v) => CsvUtil.Escape(v);

    private static string? EmptyToNull(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static decimal ParseDec(string? s) =>
        decimal.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var d) ? d : 0;

    private static decimal? ParseDecNullable(string? s) =>
        string.IsNullOrWhiteSpace(s) ? null : ParseDec(s);

    private static List<string> SplitCsvLines(string csv) =>
        csv.Replace("\r\n", "\n").Replace('\r', '\n')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

    private static List<string> SplitCsvRow(string line)
    {
        var result = new List<string>();
        var sb = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    sb.Append('"');
                    i++;
                }
                else inQuotes = !inQuotes;
            }
            else if (c == ';' && !inQuotes)
            {
                result.Add(sb.ToString());
                sb.Clear();
            }
            else sb.Append(c);
        }
        result.Add(sb.ToString());
        return result;
    }

    private static string GenerateBarcode()
    {
        var rnd = Random.Shared.NextInt64(482000000000, 482999999999);
        var body = rnd.ToString();
        var sum = 0;
        for (var i = 0; i < 12; i++)
        {
            var n = body[i] - '0';
            sum += i % 2 == 0 ? n : n * 3;
        }
        var check = (10 - sum % 10) % 10;
        return body + check;
    }
}
