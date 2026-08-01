namespace SoftForTorg.Agent.Devices;

/// <summary>Профілі протоколів ваг (хвиля 9).</summary>
public enum ScalesProfile
{
    Generic = 0,
    Cas = 1,
    Digi = 2
}

public static class ScalesProfiles
{
    public static ScalesProfile Parse(string? name) =>
        (name ?? "generic").Trim().ToLowerInvariant() switch
        {
            "cas" or "cas-ad" or "cas_ad" => ScalesProfile.Cas,
            "digi" or "digi-sm" => ScalesProfile.Digi,
            _ => ScalesProfile.Generic
        };

    public static int DefaultBaud(ScalesProfile p) => p switch
    {
        ScalesProfile.Cas => 9600,
        ScalesProfile.Digi => 9600,
        _ => 9600
    };

    /// <summary>Команда запиту ваги для профілю (може бути порожньою — continuous).</summary>
    public static byte[]? RequestFrame(ScalesProfile p) => p switch
    {
        // CAS: often responds to ENQ or "W"
        ScalesProfile.Cas => new byte[] { 0x05 }, // ENQ
        // DIGI: common "S" or continuous
        ScalesProfile.Digi => "S\r"u8.ToArray(),
        _ => "W\r"u8.ToArray()
    };

    public static string Label(ScalesProfile p) => p switch
    {
        ScalesProfile.Cas => "CAS (ENQ)",
        ScalesProfile.Digi => "DIGI (S)",
        _ => "Generic (W)"
    };
}
