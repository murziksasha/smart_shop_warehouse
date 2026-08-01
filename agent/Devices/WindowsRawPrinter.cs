using System.Runtime.InteropServices;
using System.Text;

namespace SoftForTorg.Agent.Devices;

/// <summary>Хвиля 14: raw print на Windows printer (winspool) для ESC/POS / ZPL.</summary>
public sealed class WindowsRawPrinter(string printerName, ILogger log) : IReceiptPrinter, ILabelPrinter
{
    public string Name => $"Windows raw ({printerName})";

    public Task<PrintResult> PrintAsync(string text, CancellationToken ct = default)
    {
        var bytes = EscPosCodec.Build(text);
        return Task.FromResult(SendRaw(bytes, "receipt"));
    }

    public Task<PrintResult> PrintAsync(IEnumerable<string> labels, CancellationToken ct = default)
    {
        var sb = new StringBuilder();
        foreach (var t in labels)
        {
            sb.AppendLine(t);
            sb.AppendLine(new string('-', 28));
        }
        var bytes = EscPosCodec.Build(sb.ToString());
        return Task.FromResult(SendRaw(bytes, "labels"));
    }

    public PrintResult PrintZpl(string zpl)
    {
        var bytes = Encoding.UTF8.GetBytes(zpl);
        return SendRaw(bytes, "zpl");
    }

    private PrintResult SendRaw(byte[] data, string kind)
    {
        try
        {
            if (!RawPrinterHelper.SendBytesToPrinter(printerName, data, out var err))
            {
                log.LogWarning("Raw print failed on {Printer}: {Err}", printerName, err);
                return new PrintResult("error", "winspool", null, 0);
            }
            log.LogInformation("Raw printed {Kind} {Bytes}b → {Printer}", kind, data.Length, printerName);
            return new PrintResult("printed", "winspool", printerName, data.Length);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Raw print exception");
            return new PrintResult("error", "winspool", null, 0);
        }
    }
}

/// <summary>Minimal winspool raw send (Windows only).</summary>
internal static class RawPrinterHelper
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private class DOCINFO
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string pDocName = "SoftForTorg";
        [MarshalAs(UnmanagedType.LPWStr)] public string? pOutputFile;
        [MarshalAs(UnmanagedType.LPWStr)] public string pDataType = "RAW";
    }

    [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool OpenPrinter(string pPrinterName, out IntPtr phPrinter, IntPtr pDefault);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool ClosePrinter(IntPtr hPrinter);

    [DllImport("winspool.drv", EntryPoint = "StartDocPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool StartDocPrinter(IntPtr hPrinter, int level, [In] DOCINFO di);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool EndDocPrinter(IntPtr hPrinter);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool StartPagePrinter(IntPtr hPrinter);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool EndPagePrinter(IntPtr hPrinter);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool WritePrinter(IntPtr hPrinter, IntPtr pBytes, int dwCount, out int dwWritten);

    public static bool SendBytesToPrinter(string printerName, byte[] bytes, out string error)
    {
        error = "";
        if (!OpenPrinter(printerName, out var h, IntPtr.Zero))
        {
            error = $"OpenPrinter failed ({Marshal.GetLastWin32Error()})";
            return false;
        }
        try
        {
            var di = new DOCINFO();
            if (!StartDocPrinter(h, 1, di))
            {
                error = $"StartDocPrinter failed ({Marshal.GetLastWin32Error()})";
                return false;
            }
            try
            {
                if (!StartPagePrinter(h))
                {
                    error = $"StartPagePrinter failed ({Marshal.GetLastWin32Error()})";
                    return false;
                }
                var unmanaged = Marshal.AllocCoTaskMem(bytes.Length);
                try
                {
                    Marshal.Copy(bytes, 0, unmanaged, bytes.Length);
                    if (!WritePrinter(h, unmanaged, bytes.Length, out var written) || written != bytes.Length)
                    {
                        error = $"WritePrinter failed ({Marshal.GetLastWin32Error()})";
                        return false;
                    }
                }
                finally
                {
                    Marshal.FreeCoTaskMem(unmanaged);
                    EndPagePrinter(h);
                }
            }
            finally
            {
                EndDocPrinter(h);
            }
            return true;
        }
        finally
        {
            ClosePrinter(h);
        }
    }
}
