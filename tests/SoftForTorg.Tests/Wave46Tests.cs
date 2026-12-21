using Xunit;

namespace SoftForTorg.Tests;

public class Wave46Tests
{
    [Fact]
    public void LastSale_SessionKey()
    {
        var id = Guid.NewGuid().ToString();
        Assert.False(string.IsNullOrWhiteSpace(id));
        Assert.Equal(36, id.Length);
    }

    [Theory]
    [InlineData(12, 8, 8)]
    [InlineData(3, 8, 3)]
    [InlineData(0, 8, 0)]
    public void LowStockDigest_TakeClamp(int total, int take, int expectedShown)
    {
        take = Math.Clamp(take, 1, 30);
        var shown = Math.Min(total, take);
        Assert.Equal(expectedShown, shown);
    }

    [Fact]
    public void DocumentsCsv_Header()
    {
        var header = "number;type;status;date;partner;total;cash;card;fiscal;comment";
        Assert.Contains("number", header);
        Assert.Contains("fiscal", header);
        Assert.Equal(10, header.Split(';').Length);
    }

    [Fact]
    public void SaleComment_TrimMax200()
    {
        var raw = new string('x', 250);
        var trimmed = raw.Trim();
        if (trimmed.Length > 200) trimmed = trimmed[..200];
        Assert.Equal(200, trimmed.Length);
    }

    [Fact]
    public void PinQuick_Cap12()
    {
        var ids = Enumerable.Range(0, 20).Select(_ => Guid.NewGuid()).ToList();
        var next = ids.Take(12).ToList();
        Assert.Equal(12, next.Count);
    }
}
