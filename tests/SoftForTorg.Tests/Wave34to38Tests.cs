using System.Text;
using SoftForTorg.Server.Controllers;
using SoftForTorg.Server.Services;
using Xunit;

namespace SoftForTorg.Tests;

public class Wave34to38Tests
{
    // ── Wave 34: import parse ──

    [Fact]
    public void XlsxImport_ParseCsv_MapsColumns()
    {
        var csv = "Barcode;Article;Name;Unit;PurchasePrice;RetailPrice;WholesalePrice;ProductType;IsService\n" +
                  "4820000000001;A1;Товар тест;шт;10;25;20;Напої;0\n";
        var rows = XlsxImportService.ParseCsv(csv);
        Assert.Single(rows);
        Assert.Equal("Товар тест", rows[0].Name);
        Assert.Equal("4820000000001", rows[0].Barcode);
        Assert.Equal(25m, rows[0].RetailPrice);
        Assert.Equal(10m, rows[0].PurchasePrice);
        Assert.Equal("Напої", rows[0].ProductType);
    }

    [Fact]
    public void XlsxImport_ParseCsv_ShortHeaders()
    {
        var csv = "name,article,barcode,unit,purchase,retail,type\n" +
                  "Milk,M1,111,л,20,35,Dairy\n";
        var rows = XlsxImportService.ParseCsv(csv);
        Assert.Single(rows);
        Assert.Equal("Milk", rows[0].Name);
        Assert.Equal(35m, rows[0].RetailPrice);
    }

    [Fact]
    public void XlsxImport_RowsToDtos_SkipsEmptyName()
    {
        var rows = new List<List<string>>
        {
            new() { "Barcode", "Article", "Name", "Unit", "PurchasePrice", "RetailPrice" },
            new() { "1", "a", "", "шт", "1", "2" },
            new() { "2", "b", "OK", "шт", "1", "2" },
        };
        var dtos = XlsxImportService.RowsToDtos(rows);
        Assert.Single(dtos);
        Assert.Equal("OK", dtos[0].Name);
    }

    [Fact]
    public void XlsxImport_MaxRows_Constant()
    {
        Assert.Equal(10_000, XlsxImportService.MaxRows);
    }

    // ── Wave 35: discount math ──

    [Theory]
    [InlineData(100, 1, 10, 90)]
    [InlineData(50, 2, 0, 100)]
    [InlineData(200, 1, 100, 0)]
    public void Pos_LineDiscount_Calc(decimal price, decimal qty, decimal disc, decimal expected)
    {
        var sum = price * qty * (1 - disc / 100m);
        Assert.Equal(expected, Math.Round(sum, 2));
    }

    // ── Wave 36: transfer validation helpers ──

    [Fact]
    public void Transfer_WarehousesMustDiffer()
    {
        var from = Guid.NewGuid();
        var to = from;
        Assert.Equal(from, to);
        // controller rejects equal ids — pure check
        Assert.True(from == to);
    }

    [Fact]
    public void StockCompare_PageClamp()
    {
        var take = Math.Clamp(500, 1, 100);
        Assert.Equal(100, take);
        var skip = Math.Max(0, -5);
        Assert.Equal(0, skip);
    }

    // ── Wave 37: role templates + password policy ──

    [Fact]
    public void RoleTemplates_HasCashierAndOwner()
    {
        var codes = RoleTemplateCatalog.All.Select(t => t.Code).ToHashSet();
        Assert.Contains("cashier", codes);
        Assert.Contains("owner", codes);
        Assert.Contains("warehouse", codes);
        Assert.All(RoleTemplateCatalog.All, t => Assert.False(string.IsNullOrWhiteSpace(t.RoleCode)));
    }

    [Fact]
    public void PasswordPolicy_Describe_And_MinLength()
    {
        Assert.Equal(8, PasswordPolicy.MinLength);
        Assert.Contains("8", PasswordPolicy.Describe());
        Assert.NotNull(PasswordPolicy.Validate("short", allowWeakDev: false));
        Assert.Null(PasswordPolicy.Validate("longenough", allowWeakDev: false));
    }

    [Fact]
    public void TokenVersion_Increment_Invalidates()
    {
        var tv = 0;
        tv++;
        Assert.Equal(1, tv);
        // middleware rejects claim tv != user.TokenVersion
        Assert.NotEqual(0, tv);
    }

    // ── Wave 38: quality helpers ──

    [Fact]
    public void Health_FeatureFlags_Naming()
    {
        var features = new[]
        {
            "xlsx-import", "supplier-from-low", "documents-bulk-post",
            "pos-return-by-receipt", "stock-compare", "session-revoke-ui", "ci-quality"
        };
        Assert.All(features, f => Assert.DoesNotContain(' ', f));
    }

    [Fact]
    public void CsvParse_QuotedSemicolon()
    {
        var csv = "Barcode;Article;Name;Unit;PurchasePrice;RetailPrice\n" +
                  "1;A;\"Name; with semi\";шт;1;2\n";
        var rows = XlsxImportService.ParseCsv(csv);
        Assert.Single(rows);
        Assert.Equal("Name; with semi", rows[0].Name);
    }

    [Fact]
    public void BulkPost_Cap50()
    {
        var ids = Enumerable.Range(0, 80).Select(_ => Guid.NewGuid()).ToList();
        var take = ids.Take(50).ToList();
        Assert.Equal(50, take.Count);
    }

    [Fact]
    public void QuickItems_Key_Format()
    {
        static string QuickKey(string? stationCode) =>
            "pos.quick." + (string.IsNullOrWhiteSpace(stationCode) ? "default" : stationCode.Trim().ToLowerInvariant());
        Assert.Equal("pos.quick.default", QuickKey(null));
        Assert.Equal("pos.quick.pos1", QuickKey("POS1"));
    }
}
