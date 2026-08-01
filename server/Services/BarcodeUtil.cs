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
}
