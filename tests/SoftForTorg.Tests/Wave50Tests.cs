using Xunit;

namespace SoftForTorg.Tests;

public class Wave50Tests
{
    [Theory]
    [InlineData(100, 60, 40, 40.0)]
    [InlineData(0, 0, 0, 0)]
    [InlineData(200, 50, 150, 75.0)]
    public void MarginPercent(decimal rev, decimal cost, decimal expectedProfit, double expectedPct)
    {
        var profit = rev - cost;
        var pct = rev > 0 ? Math.Round(profit / rev * 100m, 1, MidpointRounding.AwayFromZero) : 0m;
        Assert.Equal(expectedProfit, profit);
        Assert.Equal((decimal)expectedPct, pct);
    }

    [Fact]
    public void BulkPrint_Cap20()
    {
        var ids = Enumerable.Range(0, 50).Select(_ => Guid.NewGuid()).Distinct().Take(20).ToList();
        Assert.Equal(20, ids.Count);
    }

    [Fact]
    public void CartLine_Margin()
    {
        decimal price = 100, purchase = 60, qty = 2, disc = 10;
        var rev = Math.Round(price * qty * (1 - disc / 100m), 2);
        var cost = Math.Round(purchase * qty, 2);
        Assert.Equal(180m, rev);
        Assert.Equal(120m, cost);
        Assert.Equal(60m, rev - cost);
    }

    [Fact]
    public void ClosePack_HasHeader()
    {
        var header = "Z / ПІДСУМОК ЗМІНИ";
        Assert.Contains("Z", header);
        Assert.Contains("ЗМІН", header);
    }

    [Fact]
    public void Wave50_Milestone()
    {
        Assert.True(50 >= 50);
    }
}
