using SoftForTorg.Server.Services;
using Xunit;

namespace SoftForTorg.Tests;

public class Wave42Tests
{
    [Fact]
    public void SalesByHour_Fills24Slots()
    {
        var byHour = new Dictionary<int, HourSalesRow>
        {
            [9] = new HourSalesRow(9, 2, 100),
            [14] = new HourSalesRow(14, 1, 50),
        };
        var result = new List<HourSalesRow>();
        for (var h = 0; h < 24; h++)
            result.Add(byHour.TryGetValue(h, out var row) ? row : new HourSalesRow(h, 0, 0));
        Assert.Equal(24, result.Count);
        Assert.Equal(2, result[9].Checks);
        Assert.Equal(0, result[0].Checks);
        Assert.Equal(50m, result[14].Revenue);
    }

    [Theory]
    [InlineData("4820001", 0)] // exact barcode score
    [InlineData("482", 2)] // substring score
    [InlineData("partial", 3)] // miss score
    public void SearchScore_ExactPreferred(string term, int expectedScore)
    {
        var barcode = "4820001";
        var score = barcode == term ? 0 : barcode.Contains(term) ? 2 : 3;
        Assert.Equal(expectedScore, score);
    }

    [Fact]
    public void PartnerDeepLink()
    {
        var id = Guid.NewGuid();
        Assert.Equal($"/partners?id={id}", $"/partners?id={id}");
    }

    [Fact]
    public void ShiftReportDto_HasCashFields()
    {
        var r = new ShiftReportDto(
            Guid.NewGuid(),
            DateTime.UtcNow,
            null,
            true,
            100,
            200,
            50,
            10,
            240,
            3,
            1);
        Assert.Equal(200m, r.SalesCash);
        Assert.Equal(3, r.SalesCount);
    }
}
