namespace SoftForTorg.Agent.Devices;

public interface IReceiptPrinter
{
    string Name { get; }
    Task<PrintResult> PrintAsync(string text, CancellationToken ct = default);
}

public interface ILabelPrinter
{
    string Name { get; }
    Task<PrintResult> PrintAsync(IEnumerable<string> labels, CancellationToken ct = default);
}

public interface IScales
{
    string Name { get; }
    Task<WeightReading> ReadAsync(CancellationToken ct = default);
}

public interface IBankTerminal
{
    string Name { get; }
    Task<BankPayResult> PayAsync(decimal amount, CancellationToken ct = default);
}

public interface ICustomerDisplay
{
    string Name { get; }
    Task ShowAsync(string payload, CancellationToken ct = default);
}

public record PrintResult(string Status, string Mode, string? File = null, int Bytes = 0);
public record WeightReading(decimal Kg, bool Stable, string Unit = "kg");
public record BankPayResult(string Status, decimal Amount, string Rrn, string AuthCode, string CardMask, string Mode);

/// <summary>
/// Фабрика драйверів: mock/file за замовчуванням; COM — коли вказано порт у конфігу.
/// </summary>
public sealed class DeviceRegistry
{
    public IReceiptPrinter Receipt { get; }
    public ILabelPrinter Labels { get; }
    public IScales Scales { get; }
    public IBankTerminal Terminal { get; }
    public ICustomerDisplay Display { get; }

    public DeviceRegistry(IConfiguration config, ILoggerFactory logs)
    {
        var spool = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "SoftForTorg", "print-spool");
        Directory.CreateDirectory(spool);

        var printerPath = config["Agent:ReceiptPrinterPath"];
        var windowsPrinter = config["Agent:WindowsPrinterName"]; // wave 14: e.g. "POS-80C"
        var scalesPort = config["Agent:ScalesComPort"]; // e.g. COM3
        var profile = ScalesProfiles.Parse(config["Agent:ScalesProfile"]);
        var baud = config.GetValue("Agent:ScalesBaudRate", ScalesProfiles.DefaultBaud(profile));

        if (!string.IsNullOrWhiteSpace(windowsPrinter) && OperatingSystem.IsWindows())
        {
            var raw = new WindowsRawPrinter(windowsPrinter, logs.CreateLogger<WindowsRawPrinter>());
            Receipt = raw;
            Labels = raw;
        }
        else
        {
            Receipt = new FileReceiptPrinter(spool, printerPath, logs.CreateLogger<FileReceiptPrinter>());
            Labels = new FileLabelPrinter(spool, logs.CreateLogger<FileLabelPrinter>());
        }

        Scales = string.IsNullOrWhiteSpace(scalesPort)
            ? new MockScales()
            : new ComScalesDriver(scalesPort, baud, profile, logs.CreateLogger<ComScalesDriver>());
        Terminal = new MockBankTerminal(logs.CreateLogger<MockBankTerminal>());
        Display = new FileCustomerDisplay(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "SoftForTorg", "customer-display"),
            logs.CreateLogger<FileCustomerDisplay>());
    }

    public object Describe() => new
    {
        devices = new object[]
        {
            new { id = "receipt-1", type = "receipt_printer", name = Receipt.Name, driver = Receipt.GetType().Name },
            new { id = "label-1", type = "label_printer", name = Labels.Name, driver = Labels.GetType().Name },
            new { id = "scales-1", type = "scales", name = Scales.Name, driver = Scales.GetType().Name },
            new { id = "pos-1", type = "bank_terminal", name = Terminal.Name, driver = Terminal.GetType().Name },
            new { id = "disp-1", type = "customer_display", name = Display.Name, driver = Display.GetType().Name }
        }
    };
}
