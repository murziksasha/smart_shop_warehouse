using System.Security.Cryptography;
using System.Text;

namespace SoftForTorg.Server.Services;

/// <summary>RFC 6238 TOTP (30s, SHA1, 6 digits) — wave 31.</summary>
public static class TotpService
{
    public static string GenerateSecret(int bytes = 20)
    {
        var buf = RandomNumberGenerator.GetBytes(bytes);
        return Base32Encode(buf);
    }

    public static string BuildOtpAuthUrl(string issuer, string account, string secret)
    {
        var label = Uri.EscapeDataString($"{issuer}:{account}");
        var iss = Uri.EscapeDataString(issuer);
        return $"otpauth://totp/{label}?secret={secret}&issuer={iss}&digits=6&period=30";
    }

    public static bool Verify(string base32Secret, string code, int window = 1)
    {
        if (string.IsNullOrWhiteSpace(base32Secret) || string.IsNullOrWhiteSpace(code))
            return false;
        code = code.Trim().Replace(" ", "");
        if (code.Length != 6 || !code.All(char.IsDigit))
            return false;

        byte[] key;
        try { key = Base32Decode(base32Secret); }
        catch { return false; }

        var timestep = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        for (var w = -window; w <= window; w++)
        {
            if (ComputeCode(key, timestep + w) == code)
                return true;
        }
        return false;
    }

    static string ComputeCode(byte[] key, long counter)
    {
        var counterBytes = BitConverter.GetBytes(counter);
        if (BitConverter.IsLittleEndian) Array.Reverse(counterBytes);
        var hash = HMACSHA1.HashData(key, counterBytes);
        var offset = hash[^1] & 0x0F;
        var binary =
            ((hash[offset] & 0x7F) << 24)
            | (hash[offset + 1] << 16)
            | (hash[offset + 2] << 8)
            | hash[offset + 3];
        var otp = binary % 1_000_000;
        return otp.ToString("D6");
    }

    static string Base32Encode(byte[] data)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var sb = new StringBuilder((data.Length * 8 + 4) / 5);
        int buffer = data[0], next = 1, bitsLeft = 8;
        while (bitsLeft > 0 || next < data.Length)
        {
            if (bitsLeft < 5)
            {
                if (next < data.Length)
                {
                    buffer <<= 8;
                    buffer |= data[next++] & 0xFF;
                    bitsLeft += 8;
                }
                else
                {
                    var pad = 5 - bitsLeft;
                    buffer <<= pad;
                    bitsLeft += pad;
                }
            }
            var index = (buffer >> (bitsLeft - 5)) & 0x1F;
            bitsLeft -= 5;
            sb.Append(alphabet[index]);
        }
        return sb.ToString();
    }

    static byte[] Base32Decode(string input)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        input = input.Trim().Replace(" ", "").Replace("=", "").ToUpperInvariant();
        var bytes = new List<byte>(input.Length * 5 / 8);
        int buffer = 0, bitsLeft = 0;
        foreach (var c in input)
        {
            var val = alphabet.IndexOf(c);
            if (val < 0) throw new FormatException("Невірний формат base32");
            buffer = (buffer << 5) | val;
            bitsLeft += 5;
            if (bitsLeft >= 8)
            {
                bitsLeft -= 8;
                bytes.Add((byte)((buffer >> bitsLeft) & 0xFF));
            }
        }
        return bytes.ToArray();
    }
}
