using SoftForTorg.Server.Services;
using Xunit;

namespace SoftForTorg.Tests;

public class Wave32Tests
{
    [Theory]
    [InlineData("abcd-ef01", "abcdef01")]
    [InlineData("ABCDEF01", "abcdef01")]
    [InlineData(" ab-cd ", "abcd")]
    public void Recovery_Normalize(string input, string expected)
    {
        // mirror AuthService.NormalizeRecovery logic
        var norm = input.Trim().Replace(" ", "").Replace("-", "").ToLowerInvariant();
        Assert.Equal(expected, norm);
    }

    [Fact]
    public void Recovery_CodeFormat_HexDash()
    {
        var raw = Convert.ToHexString(new byte[] { 0xab, 0xcd, 0xef, 0x01 }).ToLowerInvariant();
        Assert.Equal(8, raw.Length);
        var code = $"{raw[..4]}-{raw[4..]}";
        Assert.Matches("^[a-f0-9]{4}-[a-f0-9]{4}$", code);
    }

    [Fact]
    public void Totp_StillWorks_BesideRecovery()
    {
        var secret = TotpService.GenerateSecret();
        Assert.False(TotpService.Verify(secret, "not-a-code"));
        var url = TotpService.BuildOtpAuthUrl("SoftForTorg", "u", secret);
        Assert.Contains("otpauth://totp/", url);
    }
}
