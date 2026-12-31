namespace SoftForTorg.Server.Services;

/// <summary>Safe CSV quoting with spreadsheet formula neutralization (CWE-1236).</summary>
public static class CsvUtil
{
    private static readonly char[] FormulaPrefixes = ['=', '+', '-', '@', '\t', '\r'];

    public static string Escape(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var s = value;
        if (Array.IndexOf(FormulaPrefixes, s[0]) >= 0)
            s = "'" + s;
        if (s.Contains(';') || s.Contains('"') || s.Contains('\n') || s.Contains('\r'))
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        return s;
    }
}
