namespace SoftForTorg.Shared;

public static class Permissions
{
    public const string ProductsView = "products.view";
    public const string ProductsEdit = "products.edit";
    public const string DocumentsView = "documents.view";
    public const string DocumentsPost = "documents.post";
    public const string PosUse = "pos.use";
    public const string WarehouseView = "warehouse.view";
    public const string FinanceView = "finance.view";
    public const string FinanceEdit = "finance.edit";
    public const string PartnersView = "partners.view";
    public const string PartnersEdit = "partners.edit";
    public const string ReportsView = "reports.view";
    public const string SettingsManage = "settings.manage";
    public const string UsersManage = "users.manage";
    public const string BackupManage = "backup.manage";
    public const string NetworkManage = "network.manage";
    public const string FiscalUse = "fiscal.use";
    public const string ProductionManage = "production.manage";
    public const string ServiceManage = "service.manage";
    public const string PayrollManage = "payroll.manage";
    public const string IntegrationsManage = "integrations.manage";

    public static readonly string[] All =
    [
        ProductsView, ProductsEdit, DocumentsView, DocumentsPost, PosUse,
        WarehouseView, FinanceView, FinanceEdit, PartnersView, PartnersEdit,
        ReportsView, SettingsManage, UsersManage, BackupManage, NetworkManage, FiscalUse,
        ProductionManage, ServiceManage, PayrollManage, IntegrationsManage
    ];
}

public static class Roles
{
    public const string Owner = "owner";
    public const string Admin = "admin";
    public const string Merchandiser = "merchandiser";
    public const string Cashier = "cashier";
    public const string Viewer = "viewer";
}

public enum DocumentType
{
    Receipt = 1,
    Sale = 2,
    CustomerReturn = 3,
    SupplierReturn = 4,
    WriteOff = 5,
    Inventory = 6,
    Revaluation = 7,
    Transfer = 8,
    Invoice = 9,
    InvoiceShipment = 10,
    StoreOrder = 11,
    Assembly = 12,
    ProductionAct = 13,
    Repair = 14,
    TaxInvoice = 15
}

public enum DocumentStatus
{
    Draft = 0,
    Posted = 1,
    Cancelled = 2
}

public enum InvoiceStage
{
    Draft = 0,
    Reserved = 1,
    PartiallyShipped = 2,
    Shipped = 3,
    Paid = 4,
    Cancelled = 5
}

public enum PaymentMethod
{
    Cash = 1,
    Card = 2,
    Mixed = 3,
    Transfer = 4,
    Bonus = 5,
    GiftCertificate = 6
}

public enum PartnerKind
{
    Customer = 1,
    Supplier = 2,
    Both = 3
}

public enum StockMovementKind
{
    In = 1,
    Out = 2,
    Adjustment = 3,
    Reserve = 4,
    Unreserve = 5
}

public enum PromoKind
{
    PercentOff = 1,
    FixedOff = 2,
    QtyPrice = 3
}

public enum GiftCertStatus
{
    Active = 1,
    Redeemed = 2,
    Expired = 3,
    Cancelled = 4
}

public enum OfflineQueueStatus
{
    Pending = 0,
    Processed = 1,
    Failed = 2
}

public enum FiscalStatus
{
    None = 0,
    Pending = 1,
    Fiscalized = 2,
    Failed = 3,
    OfflineQueued = 4
}

public enum SerialStatus
{
    InStock = 1,
    Sold = 2,
    InRepair = 3,
    WrittenOff = 4,
    Returned = 5
}

public enum RepairStatus
{
    Accepted = 1,
    Diagnosis = 2,
    InProgress = 3,
    WaitingParts = 4,
    Ready = 5,
    Issued = 6,
    Cancelled = 7
}

public enum ProductionOrderStatus
{
    Planned = 0,
    InProgress = 1,
    Done = 2,
    Cancelled = 3
}

public enum ShipmentCarrier
{
    NovaPoshta = 1,
    UkrPoshta = 2,
    SelfPickup = 3,
    Other = 4
}

public enum MarketplaceKind
{
    Prom = 1,
    Rozetka = 2,
    OwnSite = 3
}

public enum MessageChannel
{
    Sms = 1,
    Viber = 2,
    Email = 3
}

public enum MessageStatus
{
    Queued = 0,
    Sent = 1,
    Failed = 2,
    Delivered = 3
}

public enum BankProvider
{
    Privat24 = 1,
    Monobank = 2,
    Manual = 3
}
