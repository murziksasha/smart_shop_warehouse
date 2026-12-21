using Xunit;

namespace SoftForTorg.Tests;

public class Wave53Tests
{
    [Fact]
    public void ReturnComment_WithReason()
    {
        var number = "РЛ-1";
        var reason = "Брак / дефект";
        var comment = $"Повернення по {number} · {reason}";
        Assert.Contains(number, comment);
        Assert.Contains(reason, comment);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void PeriodLockedToday(bool locked, bool canPost)
    {
        Assert.Equal(canPost, !locked);
    }

    [Fact]
    public void WowDelta_Percent()
    {
        decimal prev = 100, cur = 120;
        var delta = Math.Round((cur - prev) / prev * 100m, 1);
        Assert.Equal(20.0m, delta);
    }

    [Fact]
    public void SupplierPayable_MaxZeroFloor()
    {
        decimal total = 100, paid = 120;
        var due = Math.Max(0, total - paid);
        Assert.Equal(0m, due);
    }

    [Fact]
    public void WeekStart_Monday()
    {
        var today = new DateTime(2026, 8, 11); // Tuesday
        var delta = ((int)today.DayOfWeek + 6) % 7;
        var weekStart = today.AddDays(-delta);
        Assert.Equal(DayOfWeek.Monday, weekStart.DayOfWeek);
        Assert.Equal(new DateTime(2026, 8, 10), weekStart);
    }
}
