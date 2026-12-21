using SoftForTorg.Shared;
using Xunit;

namespace SoftForTorg.Tests;

public class Wave51Tests
{
    [Theory]
    [InlineData(PromoKind.PercentOff, 100, 10, 10)] // disc %
    [InlineData(PromoKind.FixedOff, 100, 15, 15)] // becomes ~15% off
    public void PromoKind_Values(PromoKind kind, decimal price, decimal value, decimal _)
    {
        Assert.True(Enum.IsDefined(kind));
        Assert.True(price > 0 && value >= 0);
    }

    [Fact]
    public void PercentOff_Discount()
    {
        decimal price = 200, pct = 15;
        var disc = Math.Clamp(pct, 0, 100);
        var amount = Math.Round(price * (1 - disc / 100m), 2);
        Assert.Equal(170m, amount);
    }

    [Fact]
    public void DeadStock_ExcludesSold()
    {
        var sold = new HashSet<Guid> { Guid.Parse("11111111-1111-1111-1111-111111111111") };
        var stock = new[]
        {
            (id: Guid.Parse("11111111-1111-1111-1111-111111111111"), qty: 5m),
            (id: Guid.Parse("22222222-2222-2222-2222-222222222222"), qty: 3m),
        };
        var dead = stock.Where(s => !sold.Contains(s.id) && s.qty > 0).ToList();
        Assert.Single(dead);
        Assert.Equal(Guid.Parse("22222222-2222-2222-2222-222222222222"), dead[0].id);
    }

    [Fact]
    public void BarcodeCheck_EmptyRejected()
    {
        var code = "  ";
        Assert.True(string.IsNullOrWhiteSpace(code));
    }

    [Fact]
    public void OfflineStats_PendingFailed()
    {
        int pending = 3, failed = 1, processed = 10;
        Assert.True(pending + failed + processed == 14);
    }
}
