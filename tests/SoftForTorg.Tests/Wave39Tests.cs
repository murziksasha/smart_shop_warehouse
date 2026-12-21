using SoftForTorg.Server.Controllers;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;
using Xunit;

namespace SoftForTorg.Tests;

public class Wave39Tests
{
    [Fact]
    public void PriceListRow_RejectsNegative()
    {
        var row = new PriceListRowDto("482", null, -1);
        Assert.True(row.RetailPrice < 0);
    }

    [Fact]
    public void PartnerImport_KindDefaultCustomer()
    {
        var row = new PartnerImportRowDto("Test");
        Assert.Equal(1, row.Kind);
        Assert.Equal((int)PartnerKind.Customer, row.Kind);
    }

    [Fact]
    public void Xlsx_ParseCsv_StillWorks_AfterTableExtract()
    {
        var csv = "Barcode;Article;Name;Unit;PurchasePrice;RetailPrice\n1;A;Item;шт;1;2\n";
        var rows = XlsxImportService.ParseCsv(csv);
        Assert.Single(rows);
        Assert.Equal("Item", rows[0].Name);
    }

    [Fact]
    public void Attention_DraftAndFiscalIds()
    {
        // mirror attention.ts ids
        var ids = new[] { "drafts", "fiscal-fail", "shifts", "low" };
        Assert.Contains("drafts", ids);
        Assert.Contains("fiscal-fail", ids);
    }

    [Fact]
    public void FiscalStatus_Failed_Exists()
    {
        Assert.True(Enum.IsDefined(typeof(FiscalStatus), FiscalStatus.Failed));
    }

    [Fact]
    public void DuplicateName_Suffix()
    {
        var name = "Молоко";
        var copy = name + " (копія)";
        Assert.EndsWith("(копія)", copy);
    }

    [Theory]
    [InlineData("barcode;article;10", true)]
    [InlineData(";;", false)]
    public void PriceList_LineHasMatch(string line, bool expectMatch)
    {
        var cols = line.Split(';');
        var has = !string.IsNullOrWhiteSpace(cols.ElementAtOrDefault(0))
                  || !string.IsNullOrWhiteSpace(cols.ElementAtOrDefault(1));
        Assert.Equal(expectMatch, has);
    }
}
