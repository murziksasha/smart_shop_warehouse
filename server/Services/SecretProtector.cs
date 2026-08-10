using System.Security.Cryptography;
using System.Text;

namespace SoftForTorg.Server.Services;

/// <summary>
/// AES encrypt-at-rest for integration secrets (пРРО, API keys).
/// Key from Jwt:Key / SOFTFORTORG_JWT_KEY (or dedicated Security:DataProtectionKey).
/// Format: enc:v1:&lt;base64(iv+ciphertext)&gt;
/// </summary>
public sealed class SecretProtector
{
    public const string Prefix = "enc:v1:";
    private readonly byte[] _key;

    public SecretProtector(IConfiguration config, JwtOptions jwt)
    {
        var material = config["Security:DataProtectionKey"];
        if (string.IsNullOrWhiteSpace(material))
            material = jwt.Key;
        if (string.IsNullOrWhiteSpace(material))
            material = "SoftForTorg-Dev-Secret-Key-Change-In-Production-32+";

        _key = SHA256.HashData(Encoding.UTF8.GetBytes(material));
    }

    public string? Protect(string? plain)
    {
        if (string.IsNullOrEmpty(plain)) return plain;
        if (plain.StartsWith(Prefix, StringComparison.Ordinal)) return plain;

        var iv = RandomNumberGenerator.GetBytes(12);
        var plainBytes = Encoding.UTF8.GetBytes(plain);
        var cipher = new byte[plainBytes.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(_key, 16);
        aes.Encrypt(iv, plainBytes, cipher, tag);

        var packed = new byte[iv.Length + tag.Length + cipher.Length];
        Buffer.BlockCopy(iv, 0, packed, 0, iv.Length);
        Buffer.BlockCopy(tag, 0, packed, iv.Length, tag.Length);
        Buffer.BlockCopy(cipher, 0, packed, iv.Length + tag.Length, cipher.Length);
        return Prefix + Convert.ToBase64String(packed);
    }

    public string? Unprotect(string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return stored;
        if (!stored.StartsWith(Prefix, StringComparison.Ordinal))
            return stored; // legacy plaintext

        try
        {
            var packed = Convert.FromBase64String(stored[Prefix.Length..]);
            if (packed.Length < 12 + 16 + 1) return null;
            var iv = packed.AsSpan(0, 12);
            var tag = packed.AsSpan(12, 16);
            var cipher = packed.AsSpan(28);
            var plain = new byte[cipher.Length];
            using var aes = new AesGcm(_key, 16);
            aes.Decrypt(iv, cipher, tag, plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch
        {
            return null;
        }
    }

    public bool IsProtected(string? value) =>
        !string.IsNullOrEmpty(value) && value.StartsWith(Prefix, StringComparison.Ordinal);
}
