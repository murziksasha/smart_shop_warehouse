using SoftForTorg.Server.Services;
using Xunit;

namespace SoftForTorg.Tests;

/// <summary>Wave 29 pure unit checks (no DB host required).</summary>
public class Wave29Tests
{
    [Fact]
    public void FormatReceiptText_IncludesCompanyAndTotal()
    {
        var svc = new PrintService(null!, null!);
        var model = new ReceiptPrintModel(
            "Demo Brand Shop",
            "S-001",
            new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc),
            "Касир",
            [new ReceiptLineModel("Товар А", 2, 10, 20)],
            20,
            50,
            0,
            30,
            "Дякуємо"
        );
        var text = svc.FormatReceiptText(model);
        Assert.Contains("Demo Brand Shop", text);
        Assert.Contains("S-001", text);
        Assert.Contains("РАЗОМ", text);
        Assert.Contains("20.00", text);
        Assert.Contains("Дякуємо", text);
    }

    [Theory]
    [InlineData(0, 50, 50)]
    [InlineData(10, 50, 40)]
    [InlineData(100, 50, 0)]
    public void Change_Calculation(decimal paid, decimal total, decimal expected)
    {
        var change = Math.Max(0, paid - total);
        Assert.Equal(expected, change);
    }
}
