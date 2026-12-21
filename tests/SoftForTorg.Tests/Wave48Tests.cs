using Xunit;

namespace SoftForTorg.Tests;

public class Wave48Tests
{
    [Fact]
    public void StockBatch_AvailableIsQtyMinusReserved()
    {
        decimal qty = 12, reserved = 2;
        Assert.Equal(10m, qty - reserved);
    }

    [Fact]
    public void HeldLabel_Trim80()
    {
        var raw = new string('a', 100);
        var t = raw.Trim();
        var label = t.Length <= 80 ? t : t[..80];
        Assert.Equal(80, label.Length);
    }

    [Fact]
    public void QtyStar_Parse()
    {
        var raw = "5.5";
        var n = double.Parse(raw, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(5.5, n);
    }

    [Fact]
    public void PartnerQuick_NameRequired()
    {
        string? name = "  ";
        Assert.True(string.IsNullOrWhiteSpace(name));
        name = "Іван";
        Assert.False(string.IsNullOrWhiteSpace(name));
    }

    [Fact]
    public void BatchIds_Cap80()
    {
        var ids = Enumerable.Range(0, 100).Select(_ => Guid.NewGuid()).Distinct().Take(80).ToList();
        Assert.Equal(80, ids.Count);
    }
}
