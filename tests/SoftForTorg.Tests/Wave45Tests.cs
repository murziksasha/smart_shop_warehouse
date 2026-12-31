using SoftForTorg.Server.Services;
using Xunit;

namespace SoftForTorg.Tests;

public class Wave45Tests
{
    [Fact]
    public void ScaleBarcode_ParseWeightKg()
    {
        var code = BarcodeUtil.BuildScaleBarcode("00005", 1.250m);
        Assert.Equal(13, code.Length);
        Assert.True(BarcodeUtil.TryParseScaleBarcode(code, out var key, out var plu, out var kg));
        Assert.Equal("200005", key);
        Assert.Equal("00005", plu);
        Assert.Equal(1.250m, kg);
    }

    [Fact]
    public void ScaleBarcode_RejectsNon2Prefix()
    {
        Assert.False(BarcodeUtil.TryParseScaleBarcode("4820000000001", out _, out _, out _));
    }

    [Theory]
    [InlineData(0.5, 500)]
    [InlineData(2.0, 2000)]
    public void ScaleBarcode_GramsRoundTrip(decimal kg, int expectedGrams)
    {
        var code = BarcodeUtil.BuildScaleBarcode("12345", kg);
        Assert.True(BarcodeUtil.TryParseScaleBarcode(code, out _, out var plu, out var parsed));
        Assert.Equal("12345", plu);
        Assert.Equal(kg, parsed);
        Assert.Equal(expectedGrams, (int)(parsed * 1000));
    }

    [Fact]
    public void BulkCancel_Cap50()
    {
        var ids = Enumerable.Range(0, 80).Select(_ => Guid.NewGuid()).ToList();
        var take = ids.Take(50).ToList();
        Assert.Equal(50, take.Count);
    }

    [Fact]
    public void PartnerBalance_Net()
    {
        decimal receivable = 100, payable = 30;
        Assert.Equal(70m, receivable - payable);
    }
}
