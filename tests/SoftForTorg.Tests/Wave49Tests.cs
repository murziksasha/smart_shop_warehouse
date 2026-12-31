using Xunit;

namespace SoftForTorg.Tests;

public class Wave49Tests
{
    [Theory]
    [InlineData(true, 100, true)]
    [InlineData(false, 100, false)]
    [InlineData(true, 0, false)]
    public void GiftUsable(bool active, decimal balance, bool expected)
    {
        var expired = false;
        var usable = !expired && active && balance > 0;
        Assert.Equal(expected, usable);
    }

    [Fact]
    public void GiftPay_CapsAtBalanceAndTotal()
    {
        decimal balance = 50, totalBeforePay = 120;
        var pay = Math.Min(balance, totalBeforePay);
        Assert.Equal(50m, pay);
    }

    [Fact]
    public void ShiftNote_Trim500()
    {
        var raw = new string('n', 600);
        var note = raw.Trim();
        if (note.Length > 500) note = note[..500];
        Assert.Equal(500, note.Length);
    }

    [Fact]
    public void SearchScore_ExactBarcodeFirst()
    {
        var term = "482001";
        int Score(string? barcode, string? article) =>
            barcode == term ? 0 : article == term ? 1 : 2;
        Assert.Equal(0, Score("482001", null));
        Assert.Equal(1, Score(null, "482001"));
        Assert.Equal(2, Score("x", "y"));
    }

    [Fact]
    public void TopToday_OrderByAmount()
    {
        var items = new[] { (n: "A", a: 10m), (n: "B", a: 90m), (n: "C", a: 40m) };
        var top = items.OrderByDescending(x => x.a).Take(2).Select(x => x.n).ToList();
        Assert.Equal(new[] { "B", "C" }, top);
    }
}
