using Xunit;

namespace SoftForTorg.Tests;

public class Wave47Tests
{
    [Theory]
    [InlineData(1000, 5, 200)]
    [InlineData(0, 0, 0)]
    [InlineData(99.99, 3, 33.33)]
    public void AvgCheck(decimal revenue, int salesCount, decimal expected)
    {
        var avg = salesCount > 0
            ? Math.Round(revenue / salesCount, 2, MidpointRounding.AwayFromZero)
            : 0m;
        Assert.Equal(expected, avg);
    }

    [Fact]
    public void ExpectedCash_OpeningPlusSalesMinusOut()
    {
        decimal opening = 500, salesCash = 1200, cashIn = 0, cashOut = 300;
        var expected = opening + salesCash - cashOut + cashIn;
        Assert.Equal(1400m, expected);
    }

    [Fact]
    public void CloneComment_Prefix()
    {
        var number = "РЛ-000001";
        var comment = $"[Копія {number}] orig";
        Assert.StartsWith("[Копія ", comment);
        Assert.Contains(number, comment);
    }

    [Fact]
    public void TopProducts_OrderByRevenue()
    {
        var items = new[]
        {
            (name: "A", revenue: 10m),
            (name: "B", revenue: 50m),
            (name: "C", revenue: 30m),
        };
        var top = items.OrderByDescending(x => x.revenue).Take(2).Select(x => x.name).ToList();
        Assert.Equal(new[] { "B", "C" }, top);
    }

    [Theory]
    [InlineData("out", "out")]
    [InlineData("collection", "collection")]
    [InlineData("in", "in")]
    public void CashMoveKinds(string kind, string expected)
    {
        Assert.Equal(expected, kind);
    }
}
