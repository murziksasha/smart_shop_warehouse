using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;

namespace SoftForTorg.Server.Services;

public record ProductImportRowDto(
    string? Barcode,
    string? Article,
    string Name,
    string? Unit,
    decimal PurchasePrice,
    decimal RetailPrice,
    decimal? WholesalePrice,
    string? ProductType,
    bool IsService = false,
    int? SourceRow = null
);

public record ImportRowError(int Row, string Field, string Message);

public record ProductImportResult(
    int Created,
    int Updated,
    int Skipped,
    bool DryRun,
    List<ImportRowError> Errors,
    List<object>? Preview
);

/// <summary>Wave 34: XLSX / row-based product import with dry-run.</summary>
public class XlsxImportService(AppDbContext db, AuditService audit)
{
    public const int MaxRows = 10_000;

    public async Task<ProductImportResult> ImportProductsAsync(
        IReadOnlyList<ProductImportRowDto> rows,
        Guid userId,
        bool dryRun = false,
        string matchBy = "barcode")
    {
        var errors = new List<ImportRowError>();
        var preview = new List<object>();
        int created = 0, updated = 0, skipped = 0;

        if (rows.Count > MaxRows)
            return new ProductImportResult(0, 0, 0, dryRun,
                [new ImportRowError(0, "file", $"Максимум {MaxRows} рядків")], null);

        var types = await db.ProductTypes.ToListAsync();
        matchBy = (matchBy ?? "barcode").Trim().ToLowerInvariant();

        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var rowNo = row.SourceRow ?? (i + 2); // header = 1
            var name = (row.Name ?? "").Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                errors.Add(new ImportRowError(rowNo, "Name", "Порожня назва"));
                skipped++;
                continue;
            }

            if (row.RetailPrice < 0 || row.PurchasePrice < 0)
            {
                errors.Add(new ImportRowError(rowNo, "Price", "Ціна не може бути від’ємною"));
                skipped++;
                continue;
            }

            Product? product = null;
            if (matchBy is "article")
            {
                if (!string.IsNullOrWhiteSpace(row.Article))
                    product = await db.Products.FirstOrDefaultAsync(p => p.Article == row.Article);
            }
            else if (matchBy is "name")
            {
                product = await db.Products.FirstOrDefaultAsync(p => p.Name == name);
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(row.Barcode))
                    product = await db.Products.FirstOrDefaultAsync(p => p.Barcode == row.Barcode);
                if (product is null && !string.IsNullOrWhiteSpace(row.Article))
                    product = await db.Products.FirstOrDefaultAsync(p => p.Article == row.Article);
            }

            Guid? typeId = null;
            if (!string.IsNullOrWhiteSpace(row.ProductType))
            {
                var typeName = row.ProductType.Trim();
                var t = types.FirstOrDefault(x => x.Name.Equals(typeName, StringComparison.OrdinalIgnoreCase));
                if (t is null)
                {
                    if (!dryRun)
                    {
                        t = new ProductType { Name = typeName };
                        db.ProductTypes.Add(t);
                        types.Add(t);
                    }
                    else
                    {
                        typeId = Guid.Empty; // will create
                    }
                }
                if (t is not null) typeId = t.Id;
            }

            var unit = string.IsNullOrWhiteSpace(row.Unit) ? "шт" : row.Unit.Trim();
            var action = product is null ? "create" : "update";

            if (dryRun)
            {
                preview.Add(new
                {
                    row = rowNo,
                    action,
                    name,
                    barcode = row.Barcode,
                    article = row.Article,
                    retailPrice = row.RetailPrice,
                    purchasePrice = row.PurchasePrice
                });
                if (product is null) created++;
                else updated++;
                continue;
            }

            if (product is null)
            {
                db.Products.Add(new Product
                {
                    Name = name,
                    Article = EmptyToNull(row.Article),
                    Barcode = EmptyToNull(row.Barcode) ?? GenerateBarcode(),
                    Unit = unit,
                    PurchasePrice = row.PurchasePrice,
                    RetailPrice = row.RetailPrice,
                    WholesalePrice = row.WholesalePrice,
                    ProductTypeId = typeId is Guid g && g != Guid.Empty ? typeId : null,
                    IsService = row.IsService
                });
                created++;
            }
            else
            {
                product.Name = name;
                if (!string.IsNullOrWhiteSpace(row.Article)) product.Article = row.Article.Trim();
                if (!string.IsNullOrWhiteSpace(row.Barcode)) product.Barcode = row.Barcode.Trim();
                product.Unit = unit;
                product.PurchasePrice = row.PurchasePrice;
                product.RetailPrice = row.RetailPrice;
                product.WholesalePrice = row.WholesalePrice;
                if (typeId is Guid tid && tid != Guid.Empty) product.ProductTypeId = tid;
                product.IsService = row.IsService;
                product.UpdatedAt = DateTime.UtcNow;
                updated++;
            }
        }

        if (!dryRun)
        {
            await db.SaveChangesAsync();
            await audit.LogAsync(userId, "import_xlsx", "Product", null,
                $"created={created};updated={updated};skipped={skipped}");
        }

        return new ProductImportResult(created, updated, skipped, dryRun, errors, dryRun ? preview : null);
    }

    public static List<ProductImportRowDto> ParseXlsx(Stream stream) =>
        RowsToDtos(ParseXlsxToTable(stream));

    private const long MaxUncompressedXmlBytes = 32L * 1024 * 1024;

    private static XDocument LoadSafeXml(ZipArchiveEntry entry)
    {
        if (entry.Length > MaxUncompressedXmlBytes)
            throw new InvalidOperationException("Файл XLSX перевищує допустимий розмір.");
        using var raw = entry.Open();
        using var bounded = new LimitedReadStream(raw, MaxUncompressedXmlBytes);
        var settings = new System.Xml.XmlReaderSettings
        {
            DtdProcessing = System.Xml.DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = 20_000_000
        };
        using var reader = System.Xml.XmlReader.Create(bounded, settings);
        return XDocument.Load(reader);
    }

    private sealed class LimitedReadStream(Stream inner, long maxBytes) : Stream
    {
        private long _read;
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _read; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = inner.Read(buffer, offset, count);
            _read += n;
            if (_read > maxBytes)
                throw new InvalidOperationException("Розпакований XML у XLSX перевищує ліміт.");
            return n;
        }
    }

    /// <summary>Wave 39: raw table from XLSX for partners / generic import.</summary>
    public static List<List<string>> ParseXlsxToTable(Stream stream)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        var shared = ReadSharedStrings(zip);
        var sheetEntry = zip.GetEntry("xl/worksheets/sheet1.xml")
            ?? zip.Entries.FirstOrDefault(e => e.FullName.Contains("worksheets/sheet", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("У XLSX немає worksheet");
        var doc = LoadSafeXml(sheetEntry);
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

        var rows = new List<List<string>>();
        foreach (var rowEl in doc.Descendants(ns + "row"))
        {
            var cells = new Dictionary<int, string>();
            foreach (var c in rowEl.Elements(ns + "c"))
            {
                var r = c.Attribute("r")?.Value ?? "A1";
                var col = ColIndex(r);
                var t = c.Attribute("t")?.Value;
                var v = c.Element(ns + "v")?.Value ?? "";
                string text;
                if (t == "s" && int.TryParse(v, out var si) && si >= 0 && si < shared.Count)
                    text = shared[si];
                else if (t == "inlineStr")
                    text = c.Element(ns + "is")?.Element(ns + "t")?.Value ?? "";
                else
                    text = v;
                cells[col] = text;
            }
            if (cells.Count == 0) continue;
            var max = cells.Keys.Max();
            var line = new List<string>();
            for (var i = 0; i <= max; i++)
                line.Add(cells.TryGetValue(i, out var s) ? s : "");
            rows.Add(line);
        }
        return rows;
    }

    public static List<ProductImportRowDto> ParseCsv(string csv)
    {
        var lines = csv.Replace("\r\n", "\n").Replace('\r', '\n')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        var rows = lines.Select(SplitCsvRow).ToList();
        return RowsToDtos(rows);
    }

    public static List<ProductImportRowDto> RowsToDtos(List<List<string>> rows)
    {
        if (rows.Count < 2) return [];
        var header = rows[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
        int Idx(params string[] names)
        {
            for (var i = 0; i < header.Count; i++)
                if (names.Any(n => header[i] == n || header[i].Contains(n)))
                    return i;
            return -1;
        }

        // Support both export headers and short names
        var iBarcode = Idx("barcode", "штрихкод");
        var iArticle = Idx("article", "артикул");
        var iName = Idx("name", "назва");
        var iUnit = Idx("unit", "од");
        var iPurchase = Idx("purchaseprice", "purchase", "закуп");
        var iRetail = Idx("retailprice", "retail", "роздріб");
        var iWholesale = Idx("wholesaleprice", "wholesale", "опт");
        var iType = Idx("producttype", "type", "тип");
        var iService = Idx("isservice", "service");

        // Fallback positional: Barcode;Article;Name;Unit;Purchase;Retail;Wholesale;Type;IsService
        if (iName < 0 && header.Count >= 3)
        {
            iBarcode = 0; iArticle = 1; iName = 2; iUnit = 3;
            iPurchase = 4; iRetail = 5; iWholesale = 6; iType = 7; iService = 8;
        }
        if (iName < 0) return [];

        var list = new List<ProductImportRowDto>();
        for (var r = 1; r < rows.Count; r++)
        {
            var cols = rows[r];
            string Get(int idx) => idx >= 0 && idx < cols.Count ? cols[idx].Trim() : "";
            var name = Get(iName);
            if (string.IsNullOrWhiteSpace(name)) continue;
            list.Add(new ProductImportRowDto(
                EmptyToNull(Get(iBarcode)),
                EmptyToNull(Get(iArticle)),
                name,
                EmptyToNull(Get(iUnit)),
                ParseDec(Get(iPurchase)),
                ParseDec(Get(iRetail)),
                string.IsNullOrWhiteSpace(Get(iWholesale)) ? null : ParseDec(Get(iWholesale)),
                EmptyToNull(Get(iType)),
                Get(iService) is "1" or "true" or "TRUE" or "так",
                r + 1
            ));
        }
        return list;
    }

    static List<string> ReadSharedStrings(ZipArchive zip)
    {
        var entry = zip.GetEntry("xl/sharedStrings.xml");
        if (entry is null) return [];
        var doc = LoadSafeXml(entry);
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        return doc.Descendants(ns + "si")
            .Select(si => string.Concat(si.Descendants(ns + "t").Select(t => t.Value)))
            .ToList();
    }

    static int ColIndex(string cellRef)
    {
        var m = Regex.Match(cellRef, @"^([A-Z]+)");
        if (!m.Success) return 0;
        var s = m.Groups[1].Value;
        var n = 0;
        foreach (var c in s) n = n * 26 + (c - 'A' + 1);
        return n - 1;
    }

    static List<string> SplitCsvRow(string line)
    {
        var result = new List<string>();
        var sb = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else inQuotes = !inQuotes;
            }
            else if ((c == ';' || c == ',') && !inQuotes)
            {
                result.Add(sb.ToString());
                sb.Clear();
            }
            else sb.Append(c);
        }
        result.Add(sb.ToString());
        return result;
    }

    static string? EmptyToNull(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    static decimal ParseDec(string? s) =>
        decimal.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var d) ? d
        : decimal.TryParse(s, NumberStyles.Any, CultureInfo.GetCultureInfo("uk-UA"), out d) ? d : 0;

    static string GenerateBarcode()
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
