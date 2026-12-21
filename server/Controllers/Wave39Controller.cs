using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Server.Hubs;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record PartnerImportRowDto(
    string Name,
    int Kind = 1,
    string? Phone = null,
    string? Email = null,
    string? DiscountCardCode = null,
    decimal DiscountPercent = 0,
    decimal BonusBalance = 0,
    string? Address = null,
    int? SourceRow = null
);

public record PriceListRowDto(string? Barcode, string? Article, decimal RetailPrice, int? SourceRow = null);

/// <summary>Wave 39: partners import, price-list, product duplicate, ops attention, recent sales.</summary>
[ApiController]
[Authorize]
[Route("api")]
public class Wave39Controller(
    AppDbContext db,
    AuditService audit,
    IRealtimeNotifier realtime) : ControllerBase
{
    private Guid UserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }

    // ── Partners import ──

    [HttpPost("import-export/partners-rows")]
    [RequirePermission(Permissions.PartnersEdit)]
    public async Task<ActionResult> ImportPartnerRows(
        [FromBody] List<PartnerImportRowDto> rows,
        [FromQuery] bool dryRun = true)
    {
        if (rows is null || rows.Count == 0)
            return BadRequest(new { message = "Порожній список" });
        return Ok(await ImportPartnersInternal(rows, dryRun));
    }

    [HttpPost("import-export/partners.xlsx")]
    [RequirePermission(Permissions.PartnersEdit)]
    [RequestSizeLimit(10_000_000)]
    public async Task<ActionResult> ImportPartnersXlsx([FromQuery] bool dryRun = true)
    {
        if (!Request.HasFormContentType || Request.Form.Files.Count == 0)
            return BadRequest(new { message = "Очікується файл .xlsx або .csv" });
        var file = Request.Form.Files[0];
        await using var stream = file.OpenReadStream();
        List<List<string>> table;
        var name = file.FileName.ToLowerInvariant();
        try
        {
            if (name.EndsWith(".csv") || name.EndsWith(".txt"))
            {
                using var reader = new StreamReader(stream, Encoding.UTF8, true);
                var csv = await reader.ReadToEndAsync();
                table = ParseCsvTable(csv);
            }
            else
            {
                table = XlsxImportService.ParseXlsxToTable(stream);
            }
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = "Читання файлу: " + ex.Message });
        }

        var rows = PartnersFromTable(table);
        if (rows.Count == 0)
            return BadRequest(new { message = "Немає рядків (заголовки: Name;Kind;Phone;…)" });
        return Ok(await ImportPartnersInternal(rows, dryRun));
    }

    // ── Price list (barcode/article + retail only) ──

    [HttpPost("import-export/price-list")]
    [RequirePermission(Permissions.ProductsEdit)]
    public async Task<ActionResult> ImportPriceList(
        [FromBody] List<PriceListRowDto> rows,
        [FromServices] PriceHistoryService priceHistory,
        [FromQuery] bool dryRun = true)
    {
        if (rows is null || rows.Count == 0)
            return BadRequest(new { message = "Порожній прайс" });

        int updated = 0, skipped = 0;
        var errors = new List<object>();
        var preview = new List<object>();

        foreach (var (row, idx) in rows.Select((r, i) => (r, i)))
        {
            var rowNo = row.SourceRow ?? idx + 2;
            if (row.RetailPrice < 0)
            {
                errors.Add(new { row = rowNo, field = "RetailPrice", message = "Ціна ≥ 0" });
                skipped++;
                continue;
            }

            Product? p = null;
            if (!string.IsNullOrWhiteSpace(row.Barcode))
                p = await db.Products.FirstOrDefaultAsync(x => x.Barcode == row.Barcode && x.IsActive);
            if (p is null && !string.IsNullOrWhiteSpace(row.Article))
                p = await db.Products.FirstOrDefaultAsync(x => x.Article == row.Article && x.IsActive);

            if (p is null)
            {
                errors.Add(new { row = rowNo, field = "match", message = "Товар не знайдено" });
                skipped++;
                continue;
            }

            if (dryRun)
            {
                preview.Add(new
                {
                    row = rowNo,
                    productId = p.Id,
                    p.Name,
                    oldRetail = p.RetailPrice,
                    newRetail = row.RetailPrice
                });
                updated++;
                continue;
            }

            var oldP = p.PurchasePrice;
            var oldR = p.RetailPrice;
            var oldW = p.WholesalePrice;
            p.RetailPrice = row.RetailPrice;
            p.UpdatedAt = DateTime.UtcNow;
            priceHistory.Track(p, oldP, oldR, oldW, "import", UserId());
            updated++;
        }

        if (!dryRun)
        {
            await db.SaveChangesAsync();
            await audit.LogAsync(UserId(), "import_price_list", "Product", null,
                $"updated={updated};skipped={skipped}");
        }

        return Ok(new { updated, skipped, dryRun, errors, preview = dryRun ? preview : null });
    }

    // ── Product duplicate ──

    [HttpPost("products/{id:guid}/duplicate")]
    [RequirePermission(Permissions.ProductsEdit)]
    public async Task<ActionResult> DuplicateProduct(Guid id)
    {
        var src = await db.Products.Include(p => p.ProductType).FirstOrDefaultAsync(p => p.Id == id);
        if (src is null) return NotFound();

        var copy = new Product
        {
            Name = src.Name + " (копія)",
            Article = string.IsNullOrEmpty(src.Article) ? null : src.Article + "-copy",
            Barcode = BarcodeUtil.GenerateEan13("200"),
            Unit = src.Unit,
            PurchasePrice = src.PurchasePrice,
            RetailPrice = src.RetailPrice,
            WholesalePrice = src.WholesalePrice,
            ProductTypeId = src.ProductTypeId,
            IsService = src.IsService,
            IsActive = true
        };
        db.Products.Add(copy);
        await db.SaveChangesAsync();
        await db.Entry(copy).Reference(p => p.ProductType).LoadAsync();
        await audit.LogAsync(UserId(), "product_duplicate", "Product", copy.Id.ToString(),
            $"from={src.Id};name={copy.Name}");
        await realtime.NotifyProductChangedAsync(copy.Id, "created");

        return Ok(new ProductDto(
            copy.Id, copy.Name, copy.Article, copy.Barcode, copy.Unit,
            copy.PurchasePrice, copy.RetailPrice, copy.WholesalePrice,
            copy.ProductTypeId, copy.ProductType?.Name, copy.IsService, copy.IsActive));
    }

    // ── Recent sales for POS return ──

    [HttpGet("pos/recent-sales")]
    [RequirePermission(Permissions.PosUse, Permissions.DocumentsView)]
    public async Task<ActionResult> RecentSales([FromQuery] int take = 10)
    {
        take = Math.Clamp(take, 1, 30);
        var items = await db.Documents.AsNoTracking()
            .Where(d => d.Type == DocumentType.Sale && d.Status == DocumentStatus.Posted)
            .OrderByDescending(d => d.PostedAt ?? d.DocumentDate)
            .Take(take)
            .Select(d => new
            {
                d.Id,
                d.Number,
                d.DocumentDate,
                d.PostedAt,
                d.TotalAmount,
                partnerName = d.Partner != null ? d.Partner.Name : null,
                d.FiscalFiscalNumber,
                lineCount = d.Lines.Count
            })
            .ToListAsync();
        return Ok(items);
    }

    // ── Ops snapshot for attention ──

    [HttpGet("ops/attention")]
    [RequirePermission(Permissions.ReportsView, Permissions.DocumentsView, Permissions.PosUse)]
    public async Task<ActionResult> OpsAttention()
    {
        var drafts = await db.Documents.CountAsync(d => d.Status == DocumentStatus.Draft);
        var failedFiscal = await db.Documents.CountAsync(d =>
            d.Type == DocumentType.Sale &&
            d.Status == DocumentStatus.Posted &&
            d.FiscalStatus == FiscalStatus.Failed);
        var openShifts = await db.CashShifts.CountAsync(s => s.IsOpen);
        var lowCount = 0;
        foreach (var l in await db.StockLimits.AsNoTracking().Take(500).ToListAsync())
        {
            var bal = await db.StockBalances.AsNoTracking()
                .FirstOrDefaultAsync(b => b.WarehouseId == l.WarehouseId && b.ProductId == l.ProductId);
            if ((bal?.Quantity ?? 0) <= l.MinQty) lowCount++;
        }

        return Ok(new
        {
            draftDocuments = drafts,
            failedFiscal,
            openShifts,
            lowStockCount = lowCount,
            utc = DateTime.UtcNow
        });
    }

    async Task<object> ImportPartnersInternal(List<PartnerImportRowDto> rows, bool dryRun)
    {
        int created = 0, updated = 0, skipped = 0;
        var errors = new List<object>();
        var preview = new List<object>();

        foreach (var row in rows.Take(XlsxImportService.MaxRows))
        {
            var rowNo = row.SourceRow ?? 0;
            var name = (row.Name ?? "").Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                skipped++;
                errors.Add(new { row = rowNo, field = "Name", message = "Порожня назва" });
                continue;
            }

            Partner? partner = null;
            if (!string.IsNullOrWhiteSpace(row.DiscountCardCode))
                partner = await db.Partners.FirstOrDefaultAsync(p => p.DiscountCardCode == row.DiscountCardCode);
            if (partner is null && !string.IsNullOrWhiteSpace(row.Phone))
                partner = await db.Partners.FirstOrDefaultAsync(p => p.Phone == row.Phone);
            if (partner is null)
                partner = await db.Partners.FirstOrDefaultAsync(p => p.Name == name);

            var action = partner is null ? "create" : "update";
            if (dryRun)
            {
                preview.Add(new { row = rowNo, action, name, phone = row.Phone });
                if (partner is null) created++;
                else updated++;
                continue;
            }

            var kind = Enum.IsDefined(typeof(PartnerKind), row.Kind)
                ? (PartnerKind)row.Kind
                : PartnerKind.Customer;

            if (partner is null)
            {
                db.Partners.Add(new Partner
                {
                    Name = name,
                    Kind = kind,
                    Phone = TrimOrNull(row.Phone),
                    Email = TrimOrNull(row.Email),
                    DiscountCardCode = TrimOrNull(row.DiscountCardCode),
                    DiscountPercent = row.DiscountPercent,
                    BonusBalance = row.BonusBalance,
                    Address = TrimOrNull(row.Address)
                });
                created++;
            }
            else
            {
                partner.Name = name;
                partner.Kind = kind;
                partner.Phone = TrimOrNull(row.Phone);
                partner.Email = TrimOrNull(row.Email);
                partner.DiscountCardCode = TrimOrNull(row.DiscountCardCode);
                partner.DiscountPercent = row.DiscountPercent;
                partner.BonusBalance = row.BonusBalance;
                partner.Address = TrimOrNull(row.Address);
                updated++;
            }
        }

        if (!dryRun)
        {
            await db.SaveChangesAsync();
            await audit.LogAsync(UserId(), "import_partners", "Partner", null,
                $"created={created};updated={updated};skipped={skipped}");
        }

        return new { created, updated, skipped, dryRun, errors, preview = dryRun ? preview : null };
    }

    static string? TrimOrNull(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    static List<List<string>> ParseCsvTable(string csv)
    {
        var lines = csv.Replace("\r\n", "\n").Replace('\r', '\n')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        // reuse product csv parser then rebuild - simpler: use ParseCsv for products style
        return lines.Select(line =>
        {
            // crude split on ; with quotes
            var result = new List<string>();
            var sb = new StringBuilder();
            var inQ = false;
            foreach (var c in line)
            {
                if (c == '"') { inQ = !inQ; continue; }
                if ((c == ';' || c == ',') && !inQ) { result.Add(sb.ToString()); sb.Clear(); }
                else sb.Append(c);
            }
            result.Add(sb.ToString());
            return result;
        }).ToList();
    }

    static List<PartnerImportRowDto> PartnersFromTable(List<List<string>> table)
    {
        if (table.Count < 2) return [];
        var header = table[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
        int Idx(params string[] names)
        {
            for (var i = 0; i < header.Count; i++)
                if (names.Any(n => header[i] == n || header[i].Contains(n)))
                    return i;
            return -1;
        }
        var iName = Idx("name", "назва");
        var iKind = Idx("kind", "тип");
        var iPhone = Idx("phone", "тел");
        var iEmail = Idx("email");
        var iCard = Idx("discountcardcode", "card", "карт");
        var iDisc = Idx("discountpercent", "discount", "зниж");
        var iBonus = Idx("bonusbalance", "bonus");
        var iAddr = Idx("address", "адрес");
        if (iName < 0 && header.Count >= 1) { iName = 0; iKind = 1; iPhone = 2; iEmail = 3; iCard = 4; iDisc = 5; iBonus = 6; iAddr = 7; }
        if (iName < 0) return [];

        string Get(List<string> cols, int i) => i >= 0 && i < cols.Count ? cols[i].Trim() : "";
        var list = new List<PartnerImportRowDto>();
        for (var r = 1; r < table.Count; r++)
        {
            var cols = table[r];
            var name = Get(cols, iName);
            if (string.IsNullOrWhiteSpace(name)) continue;
            int.TryParse(Get(cols, iKind), out var kind);
            decimal.TryParse(Get(cols, iDisc), System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out var disc);
            decimal.TryParse(Get(cols, iBonus), System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out var bonus);
            list.Add(new PartnerImportRowDto(
                name,
                kind == 0 ? 1 : kind,
                TrimOrNull(Get(cols, iPhone)),
                TrimOrNull(Get(cols, iEmail)),
                TrimOrNull(Get(cols, iCard)),
                disc,
                bonus,
                TrimOrNull(Get(cols, iAddr)),
                r + 1
            ));
        }
        return list;
    }
}
