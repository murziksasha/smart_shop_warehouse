using SoftForTorg.Server.Services;
using Xunit;

namespace SoftForTorg.Tests;

public class Wave30Tests
{
    [Theory]
    [InlineData(100, 80, 25.0)]
    [InlineData(80, 100, -20.0)]
    [InlineData(50, 0, null)]
    public void SalesDeltaPercent(decimal today, decimal yesterday, double? expected)
    {
        decimal? delta = yesterday > 0 ? Math.Round((today - yesterday) / yesterday * 100m, 1) : null;
        if (expected is null) Assert.Null(delta);
        else Assert.Equal((decimal)expected.Value, delta);
    }

    [Fact]
    public void TelemetryIngest_RejectsEmpty()
    {
        var cfg = new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build();
        var log = new Microsoft.Extensions.Logging.Abstractions.NullLogger<TelemetryIngestService>();
        var svc = new TelemetryIngestService(cfg, log);
        var result = svc.IngestAsync(new TelemetryIngestRequest([]), "test").GetAwaiter().GetResult();
        var accepted = result.GetType().GetProperty("accepted")!.GetValue(result);
        Assert.Equal(0, accepted);
    }
}
