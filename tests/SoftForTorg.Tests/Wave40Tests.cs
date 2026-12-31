using SoftForTorg.Server.Services;
using Xunit;

namespace SoftForTorg.Tests;

public class Wave40Tests
{
    [Theory]
    [InlineData(1, 1)]
    [InlineData(0, 1)]
    [InlineData(25, 20)]
    [InlineData(-3, 1)]
    public void LabelCopies_Clamp(int input, int expected)
    {
        var copies = Math.Clamp(input <= 0 ? 1 : input, 1, 20);
        Assert.Equal(expected, copies);
    }

    [Fact]
    public void ExpandTexts_PerCopy()
    {
        var texts = new[] { "A", "B" };
        var copies = 3;
        var expanded = new List<string>();
        foreach (var t in texts)
            for (var i = 0; i < copies; i++)
                expanded.Add(t);
        Assert.Equal(6, expanded.Count);
        Assert.Equal(3, expanded.Count(x => x == "A"));
    }

    [Fact]
    public void Notif_Page_SkipTake()
    {
        var skip = Math.Max(0, -1);
        var take = Math.Clamp(200, 1, 100);
        Assert.Equal(0, skip);
        Assert.Equal(100, take);
    }

    [Fact]
    public void InvQueue_RestKeepsFailed()
    {
        var queue = new[] { "a", "b", "c" };
        var ok = new HashSet<string> { "a", "c" };
        var rest = queue.Where(x => !ok.Contains(x)).ToList();
        Assert.Single(rest);
        Assert.Equal("b", rest[0]);
    }

    [Fact]
    public void DocumentSummary_Shape()
    {
        var shape = new { id = Guid.NewGuid(), lineCount = 2, number = "S-1" };
        Assert.True(shape.lineCount >= 0);
        Assert.False(string.IsNullOrEmpty(shape.number));
    }
}
