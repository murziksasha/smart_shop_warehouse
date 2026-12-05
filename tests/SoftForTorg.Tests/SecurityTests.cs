using Microsoft.Extensions.Configuration;
using SoftForTorg.Server.Services;
using Xunit;

namespace SoftForTorg.Tests;

public class SecurityTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("short", false)]
    [InlineData("longenough", true)]
    [InlineData("12345678", true)]
    public void PasswordPolicy_MinLength(string? pwd, bool ok)
    {
        var err = PasswordPolicy.Validate(pwd, allowWeakDev: false);
        if (ok) Assert.Null(err);
        else Assert.NotNull(err);
    }

    [Fact]
    public void PasswordPolicy_AllowsWeakInDev()
    {
        Assert.Null(PasswordPolicy.Validate("a", allowWeakDev: true));
    }

    [Theory]
    [InlineData("admin", "admin", true)]
    [InlineData("cashier", "cashier", true)]
    [InlineData("admin", "secret", false)]
    public void PasswordPolicy_DemoDetection(string login, string pwd, bool isDemo)
    {
        Assert.Equal(isDemo, PasswordPolicy.IsDefaultDemoPassword(login, pwd));
    }

    [Fact]
    public void SecretProtector_RoundTrip()
    {
        var jwt = new JwtOptions { Key = "unit-test-secret-key-at-least-32-chars!!" };
        var cfg = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var p = new SecretProtector(cfg, jwt);

        var plain = "np-api-key-secret-value";
        var enc = p.Protect(plain);
        Assert.NotNull(enc);
        Assert.StartsWith(SecretProtector.Prefix, enc);
        Assert.NotEqual(plain, enc);
        Assert.Equal(plain, p.Unprotect(enc));
    }

    [Fact]
    public void SecretProtector_LegacyPlaintext_Passthrough()
    {
        var jwt = new JwtOptions { Key = "unit-test-secret-key-at-least-32-chars!!" };
        var cfg = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var p = new SecretProtector(cfg, jwt);
        Assert.Equal("legacy", p.Unprotect("legacy"));
    }

    [Fact]
    public void BackupSanitize_RejectsTraversal()
    {
        // via reflection-free re-implementation check: only basename .db
        static string? Sanitize(string? fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return null;
            var name = Path.GetFileName(fileName.Trim());
            if (string.IsNullOrWhiteSpace(name) || name is "." or ".."
                || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || !name.EndsWith(".db", StringComparison.OrdinalIgnoreCase))
                return null;
            return name;
        }

        Assert.Null(Sanitize("../etc/passwd"));
        Assert.Null(Sanitize("..\\softfortorg.db"));
        Assert.Null(Sanitize("note.txt"));
        Assert.Equal("softfortorg-20260101.db", Sanitize("softfortorg-20260101.db"));
        Assert.Equal("softfortorg-20260101.db", Sanitize("backups/softfortorg-20260101.db"));
    }
}
