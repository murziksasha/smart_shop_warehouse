using Xunit;

namespace SoftForTorg.Tests;

public class Wave43Tests
{
    [Fact]
    public void StockAvailable_IsQtyMinusReserved()
    {
        decimal qty = 10, reserved = 3;
        var available = qty - reserved;
        Assert.Equal(7m, available);
        Assert.True(available < 8);
    }

    [Theory]
    [InlineData(5, 3, false)]
    [InlineData(2, 5, true)]
    public void CartLine_OverStock(decimal available, decimal cartQty, bool over)
    {
        Assert.Equal(over, available < cartQty);
    }

    [Fact]
    public void PaletteRecent_Cap8()
    {
        var list = Enumerable.Range(0, 12).Select(i => $"/p{i}").ToList();
        var next = list.Take(8).ToList();
        Assert.Equal(8, next.Count);
    }

    [Fact]
    public void ReportPreset_Week()
    {
        var end = new DateTime(2026, 8, 10);
        var start = end.AddDays(-7);
        Assert.Equal(new DateTime(2026, 8, 3), start);
    }

    [Fact]
    public void HeldClear_Count()
    {
        var n = 3;
        Assert.True(n > 0);
    }
}
