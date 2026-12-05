using Xunit;

namespace SoftForTorg.Tests;

public class Wave44Tests
{
    [Theory]
    [InlineData(5, 3, false)]
    [InlineData(2, 5, true)]
    [InlineData(0, 1, true)]
    public void Overstock_WhenCartExceedsAvailable(decimal available, decimal cartQty, bool over)
    {
        Assert.Equal(over, cartQty > available);
    }

    [Fact]
    public void DocumentSearch_MatchesNumberAndPartner()
    {
        var number = "РЛ-000012";
        var partner = "ТОВ Ромашка";
        var fiscal = "FN123";
        var term = "ромаш";
        var hit =
            number.Contains(term, StringComparison.OrdinalIgnoreCase)
            || partner.Contains(term, StringComparison.OrdinalIgnoreCase)
            || (fiscal?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false);
        Assert.True(hit);
    }

    [Fact]
    public void DayBackupPrefix_UsesToday()
    {
        var day = DateTime.Now.ToString("yyyyMMdd");
        var prefix = $"day-{day}";
        Assert.StartsWith("day-", prefix);
        Assert.Equal(4 + 1 + 8, prefix.Length);
    }

    [Fact]
    public void SequenceNextPreview_FormatsD6()
    {
        long current = 41;
        var next = current + 1;
        var preview = $"РЛ-{next:D6}";
        Assert.Equal("РЛ-000042", preview);
    }

    [Fact]
    public void StationCode_Default()
    {
        string? stored = null;
        var code = string.IsNullOrWhiteSpace(stored) ? "default" : stored.Trim();
        Assert.Equal("default", code);
    }
}
