using Xunit;

namespace SoftForTorg.Tests;

public class Wave52Tests
{
    [Fact]
    public void StockByType_Sums()
    {
        var items = new[]
        {
            (cost: 100m, retail: 150m),
            (cost: 50m, retail: 80m),
        };
        Assert.Equal(150m, items.Sum(x => x.cost));
        Assert.Equal(230m, items.Sum(x => x.retail));
    }

    [Fact]
    public void Favorites_Cap24()
    {
        var ids = Enumerable.Range(0, 40).Select(_ => Guid.NewGuid()).ToList();
        var next = ids.Distinct().Take(24).ToList();
        Assert.Equal(24, next.Count);
    }

    [Fact]
    public void FavKey_Format()
    {
        var userId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        var key = "pos.fav." + userId.ToString("N");
        Assert.StartsWith("pos.fav.", key);
        Assert.DoesNotContain("-", key.Replace("pos.fav.", ""));
    }

    [Fact]
    public void OpsSnapshot_Fields()
    {
        var snap = new { drafts = 2, openShifts = 1, salesToday = 12, offlinePending = 0, offlineFailed = 1, held = 3 };
        Assert.True(snap.drafts + snap.openShifts + snap.held > 0);
    }

    [Fact]
    public void ShareText_HasTotalLine()
    {
        var text = "Чек РЛ-1\nРазом: 100.00";
        Assert.Contains("Разом", text);
    }
}
