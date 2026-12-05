namespace SoftForTorg.Server.Services;

/// <summary>Генерація / перевірка EAN-13 (внутрішні коди, не GS1-сертифіковані).</summary>
public static class BarcodeUtil
{
    public static string GenerateEan13(string prefix = "200")
    {
        prefix = new string((prefix ?? "200").Where(char.IsDigit).ToArray());
        if (prefix.Length is < 1 or > 12)
            prefix = "200";

        var body = prefix;
        while (body.Length < 12)
            body += Random.Shared.Next(0, 10).ToString();
        body = body[..12];
        return body + CheckDigit(body);
    }

    public static bool ValidateEan13(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length != 13 || !code.All(char.IsDigit))
            return false;
        return code[12] == CheckDigit(code[..12]);
    }

    public static char CheckDigit(string twelveDigits)
    {
        var sum = 0;
        for (var i = 0; i < 12; i++)
        {
            var d = twelveDigits[i] - '0';
            sum += (i % 2 == 0) ? d : d * 3;
        }
        var mod = sum % 10;
        var check = mod == 0 ? 0 : 10 - mod;
        return (char)('0' + check);
    }

    /// <summary>
    /// Wave 45: scale / weight EAN-13 (internal UA/EU).
    /// 13 digits: 2 + PLU(5) + weight grams(5) + filler(1) + check(1).
    /// productKey = first 6 chars ("2"+PLU) for barcode prefix / article PLU lookup.
    /// </summary>
    public static bool TryParseScaleBarcode(string? code, out string productKey, out string plu, out decimal weightKg)
    {
        productKey = "";
        plu = "";
        weightKg = 0;
        if (string.IsNullOrWhiteSpace(code) || code.Length != 13 || !code.All(char.IsDigit))
            return false;
        if (code[0] != '2')
            return false;
        plu = code.Substring(1, 5);
        productKey = code[..6]; // "2" + PLU
        if (!int.TryParse(code.AsSpan(6, 5), out var grams) || grams <= 0)
            return false;
        weightKg = Math.Round(grams / 1000m, 3, MidpointRounding.AwayFromZero);
        if (weightKg <= 0 || weightKg > 99.999m)
            return false;
        return true;
    }

    /// <summary>Build demo scale barcode for PLU + weight kg (tests/seed).</summary>
    public static string BuildScaleBarcode(string plu5, decimal weightKg)
    {
        var plu = new string((plu5 ?? "00001").Where(char.IsDigit).ToArray()).PadLeft(5, '0');
        if (plu.Length > 5) plu = plu[^5..];
        var grams = (int)Math.Round(weightKg * 1000m, MidpointRounding.AwayFromZero);
        grams = Math.Clamp(grams, 1, 99999);
        // body 12 digits: 2 + PLU5 + grams5 + filler0
        var body = "2" + plu + grams.ToString("D5") + "0";
        return body + CheckDigit(body);
    }
}
