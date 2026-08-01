using System.Text;

namespace SoftForTorg.Agent.Devices;

public sealed class FileReceiptPrinter(string spoolDir, string? directPath, ILogger log) : IReceiptPrinter
{
    public string Name => string.IsNullOrWhiteSpace(directPath) ? "ESC/POS (file spool)" : $"ESC/POS ({directPath})";

    public async Task<PrintResult> PrintAsync(string text, CancellationToken ct = default)
    {
        var file = Path.Combine(spoolDir, $"receipt-{DateTime.Now:yyyyMMdd-HHmmss-fff}.txt");
        await File.WriteAllTextAsync(file, text, Encoding.UTF8, ct);
        var escPos = EscPosCodec.Build(text);
        var bin = Path.ChangeExtension(file, ".bin");
        await File.WriteAllBytesAsync(bin, escPos, ct);

        if (!string.IsNullOrWhiteSpace(directPath))
        {
            try { await File.WriteAllBytesAsync(directPath, escPos, ct); }
            catch (Exception ex) { log.LogWarning(ex, "Direct printer path write failed"); }
        }

        log.LogInformation("Receipt spooled: {File}", file);
        return new PrintResult("queued", "file", file, escPos.Length);
    }
}

public sealed class FileLabelPrinter(string spoolDir, ILogger log) : ILabelPrinter
{
    public string Name => "Label (file spool)";

    public async Task<PrintResult> PrintAsync(IEnumerable<string> labels, CancellationToken ct = default)
    {
        var file = Path.Combine(spoolDir, $"labels-{DateTime.Now:yyyyMMdd-HHmmss-fff}.txt");
        var sb = new StringBuilder();
        foreach (var t in labels)
        {
            sb.AppendLine(t);
            sb.AppendLine(new string('-', 28));
        }
        await File.WriteAllTextAsync(file, sb.ToString(), Encoding.UTF8, ct);
        log.LogInformation("Labels spooled: {File}", file);
        return new PrintResult("queued", "file", file);
    }
}

public sealed class MockScales : IScales
{
    public string Name => "Mock scales";
    public Task<WeightReading> ReadAsync(CancellationToken ct = default)
    {
        var kg = Math.Round(0.2 + Random.Shared.NextDouble() * 2.5, 3);
        return Task.FromResult(new WeightReading((decimal)kg, true));
    }
}

/// <summary>
/// COM-ваги (хвилі 8–9): профілі Generic / CAS / DIGI + System.IO.Ports.
/// Fallback: mock, якщо порт недоступний.
/// </summary>
public sealed class ComScalesDriver(string portName, int baudRate, ScalesProfile profile, ILogger log) : IScales
{
    public string Name => $"COM {ScalesProfiles.Label(profile)} ({portName}@{baudRate})";

    public Task<WeightReading> ReadAsync(CancellationToken ct = default)
    {
        try
        {
            using var port = new System.IO.Ports.SerialPort(portName, baudRate)
            {
                ReadTimeout = 900,
                WriteTimeout = 500,
                NewLine = "\r\n",
                DtrEnable = true,
                RtsEnable = true
            };
            port.Open();

            var frame = ScalesProfiles.RequestFrame(profile);
            if (frame is { Length: > 0 })
            {
                try { port.Write(frame, 0, frame.Length); }
                catch { /* ignore write */ }
            }

            Thread.Sleep(profile == ScalesProfile.Cas ? 180 : 120);
            var raw = port.BytesToRead > 0 ? port.ReadExisting() : "";
            if (string.IsNullOrWhiteSpace(raw))
            {
                try { raw = port.ReadLine(); }
                catch { /* timeout */ }
            }
            // second chance for continuous CAS stream
            if (string.IsNullOrWhiteSpace(raw) && profile == ScalesProfile.Cas)
            {
                Thread.Sleep(100);
                raw = port.BytesToRead > 0 ? port.ReadExisting() : raw;
            }
            port.Close();

            if (TryParseKg(raw, profile, out var kg, out var stable))
            {
                log.LogInformation("COM scales {Port}/{Profile} → {Kg} kg stable={Stable}", portName, profile, kg, stable);
                return Task.FromResult(new WeightReading(kg, stable));
            }

            log.LogWarning("COM scales unparsed on {Port}: {Raw}", portName, raw);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "COM scales {Port} failed — mock weight", portName);
        }

        var mock = Math.Round(0.5 + Random.Shared.NextDouble() * 1.5, 3);
        return Task.FromResult(new WeightReading((decimal)mock, false));
    }

    private static bool TryParseKg(string raw, ScalesProfile profile, out decimal kg, out bool stable)
    {
        kg = 0;
        stable = true;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        // CAS often: "ST,GS,+  1.234kg" or "US,NT,+..."
        if (profile == ScalesProfile.Cas)
        {
            if (raw.Contains("US", StringComparison.OrdinalIgnoreCase)) stable = false;
            if (raw.Contains("ST", StringComparison.OrdinalIgnoreCase)) stable = true;
        }

        var cleaned = raw.Replace(',', '.');
        // prefer number near "kg"
        var kgIdx = cleaned.IndexOf("kg", StringComparison.OrdinalIgnoreCase);
        var search = kgIdx > 0 ? cleaned[..kgIdx] : cleaned;

        var sb = new System.Text.StringBuilder();
        var started = false;
        for (var i = 0; i < search.Length; i++)
        {
            var ch = search[i];
            if (char.IsDigit(ch) || ch == '.' || (ch == '-' && !started) || (ch == '+' && !started))
            {
                if (ch != '+') sb.Append(ch);
                started = true;
            }
            else if (started && sb.Length > 0)
            {
                // keep scanning for last number (CAS pads spaces)
                if (decimal.TryParse(sb.ToString(), System.Globalization.NumberStyles.Any,
                        System.Globalization.CultureInfo.InvariantCulture, out var trial)
                    && trial >= 0 && trial < 500)
                {
                    kg = trial;
                }
                sb.Clear();
                started = false;
            }
        }
        if (sb.Length > 0
            && decimal.TryParse(sb.ToString(), System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out var last)
            && last >= 0 && last < 500)
        {
            kg = last;
        }

        return kg > 0 || (kg == 0 && started);
    }
}

public sealed class MockBankTerminal(ILogger log) : IBankTerminal
{
    public string Name => "Mock bank terminal";

    public async Task<BankPayResult> PayAsync(decimal amount, CancellationToken ct = default)
    {
        await Task.Delay(300, ct);
        var rrn = Random.Shared.NextInt64(100000000000, 999999999999).ToString();
        var auth = Random.Shared.Next(100000, 999999).ToString();
        log.LogInformation("Bank terminal pay {Amount} RRN={Rrn}", amount, rrn);
        return new BankPayResult(
            "approved",
            amount,
            rrn,
            auth,
            "****" + Random.Shared.Next(1000, 9999),
            "mock");
    }
}

public sealed class FileCustomerDisplay(string dir, ILogger log) : ICustomerDisplay
{
    public string Name => "Customer display (file)";

    public Task ShowAsync(string payload, CancellationToken ct = default)
    {
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "current.txt");
        File.WriteAllText(file, payload, Encoding.UTF8);
        log.LogInformation("Customer display updated");
        return Task.CompletedTask;
    }
}

public static class EscPosCodec
{
    public static byte[] Build(string text)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var list = new List<byte> { 0x1B, 0x40 };
        try { list.AddRange(Encoding.GetEncoding(866).GetBytes(text)); }
        catch { list.AddRange(Encoding.UTF8.GetBytes(text)); }
        list.AddRange(new byte[] { 0x0A, 0x0A, 0x1D, 0x56, 0x00 });
        return list.ToArray();
    }
}
