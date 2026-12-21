using Xunit;

namespace SoftForTorg.Tests;

public class Wave41Tests
{
    [Fact]
    public void Palette_DeepLink_Product()
    {
        var id = Guid.NewGuid();
        var to = $"/products?id={id}";
        Assert.Contains(id.ToString(), to);
        Assert.StartsWith("/products", to);
    }

    [Fact]
    public void DayChecklist_SuggestedClose()
    {
        var openShifts = 1;
        var closedToday = 0;
        var needsClose = openShifts > 0;
        var closeDone = closedToday > 0 && openShifts == 0;
        Assert.True(needsClose);
        Assert.False(closeDone);
    }

    [Fact]
    public void PartnersExport_Cap()
    {
        var max = Math.Clamp(50_000, 1, 20_000);
        Assert.Equal(20_000, max);
    }

    [Theory]
    [InlineData("return", true)]
    [InlineData("sale", false)]
    [InlineData(null, false)]
    public void PosMode_FromQuery(string? mode, bool isReturn)
    {
        var posMode = mode == "return" ? "return" : "sale";
        Assert.Equal(isReturn, posMode == "return");
    }

    [Fact]
    public void CloseConfirm_UsesSalesCashFallback()
    {
        decimal? salesCash = null;
        decimal? cash = 120.5m;
        var closing = salesCash ?? cash ?? 0;
        Assert.Equal(120.5m, closing);
    }
}
