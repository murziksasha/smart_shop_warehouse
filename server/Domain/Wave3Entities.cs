using SoftForTorg.Shared;

namespace SoftForTorg.Server.Domain;

public class StorageLocation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    public string Code { get; set; } = ""; // A-01-03
    public string? Name { get; set; }
    public bool IsActive { get; set; } = true;
}

public class ProductLocation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WarehouseId { get; set; }
    public Guid ProductId { get; set; }
    public Guid StorageLocationId { get; set; }
    public StorageLocation? StorageLocation { get; set; }
    public decimal Quantity { get; set; }
}

public class SerialNumber
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductId { get; set; }
    public Product? Product { get; set; }
    public Guid? WarehouseId { get; set; }
    public string Serial { get; set; } = "";
    public SerialStatus Status { get; set; } = SerialStatus.InStock;
    public int WarrantyMonths { get; set; } = 12;
    public DateTime? SoldAt { get; set; }
    public DateTime? WarrantyUntil { get; set; }
    public Guid? SaleDocumentId { get; set; }
    public Guid? PartnerId { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class RepairTicket
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public RepairStatus Status { get; set; } = RepairStatus.Accepted;
    public Guid? PartnerId { get; set; }
    public Partner? Partner { get; set; }
    public Guid? ProductId { get; set; }
    public Product? Product { get; set; }
    public Guid? SerialNumberId { get; set; }
    public SerialNumber? SerialNumber { get; set; }
    public string DeviceDescription { get; set; } = "";
    public string? Defect { get; set; }
    public string? Diagnosis { get; set; }
    public string? WorkDone { get; set; }
    public decimal PartsCost { get; set; }
    public decimal LaborCost { get; set; }
    public decimal TotalCost { get; set; }
    public bool UnderWarranty { get; set; }
    public Guid? WarehouseId { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReadyAt { get; set; }
    public DateTime? IssuedAt { get; set; }
    public ICollection<RepairPart> Parts { get; set; } = new List<RepairPart>();
}

public class RepairPart
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RepairTicketId { get; set; }
    public RepairTicket? RepairTicket { get; set; }
    public Guid ProductId { get; set; }
    public Product? Product { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
}

public class TechCard
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductId { get; set; } // finished good
    public Product? Product { get; set; }
    public string Name { get; set; } = "";
    public decimal OutputQty { get; set; } = 1;
    public string? Notes { get; set; }
    public bool IsActive { get; set; } = true;
    public ICollection<TechCardLine> Lines { get; set; } = new List<TechCardLine>();
}

public class TechCardLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TechCardId { get; set; }
    public TechCard? TechCard { get; set; }
    public Guid MaterialProductId { get; set; }
    public Product? MaterialProduct { get; set; }
    public decimal Quantity { get; set; }
}

public class ProductionOrder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public Guid TechCardId { get; set; }
    public TechCard? TechCard { get; set; }
    public Guid WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    public decimal PlannedQty { get; set; }
    public decimal ProducedQty { get; set; }
    public ProductionOrderStatus Status { get; set; } = ProductionOrderStatus.Planned;
    public decimal MaterialCost { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
}

public class PayrollRule
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? UserId { get; set; } // null = default
    public decimal BaseSalary { get; set; }
    public decimal SalePercent { get; set; } // % of revenue
    public decimal ProfitPercent { get; set; }
    public bool IsActive { get; set; } = true;
}

public class PayrollPeriod
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime PeriodFrom { get; set; }
    public DateTime PeriodTo { get; set; }
    public string Status { get; set; } = "open"; // open | closed
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<PayrollLine> Lines { get; set; } = new List<PayrollLine>();
}

public class PayrollLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PayrollPeriodId { get; set; }
    public PayrollPeriod? PayrollPeriod { get; set; }
    public Guid UserId { get; set; }
    public User? User { get; set; }
    public decimal SalesAmount { get; set; }
    public decimal ProfitAmount { get; set; }
    public decimal BaseSalary { get; set; }
    public decimal Bonus { get; set; }
    public decimal Total { get; set; }
}

public class StockLimit
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WarehouseId { get; set; }
    public Guid ProductId { get; set; }
    public Product? Product { get; set; }
    public decimal MinQty { get; set; }
    public decimal MaxQty { get; set; }
    public Guid? PreferredSupplierId { get; set; }
}

public class Shipment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public ShipmentCarrier Carrier { get; set; } = ShipmentCarrier.NovaPoshta;
    public string? Ttn { get; set; }
    public string Status { get; set; } = "created";
    public Guid? DocumentId { get; set; }
    public Guid? PartnerId { get; set; }
    public string? RecipientName { get; set; }
    public string? RecipientPhone { get; set; }
    public string? City { get; set; }
    public string? WarehouseRef { get; set; }
    public string? Address { get; set; }
    public decimal DeclaredValue { get; set; }
    public decimal WeightKg { get; set; } = 1;
    public string? ProviderResponse { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class MarketplaceConnection
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public MarketplaceKind Kind { get; set; }
    public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public string? ApiKey { get; set; }
    public string? ApiSecret { get; set; }
    public string? ShopId { get; set; }
    public DateTime? LastSyncAt { get; set; }
    public string? LastSyncStatus { get; set; }
}

public class MarketplaceOrder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConnectionId { get; set; }
    public MarketplaceConnection? Connection { get; set; }
    public string ExternalId { get; set; } = "";
    public string Status { get; set; } = "new";
    public string CustomerName { get; set; } = "";
    public string? CustomerPhone { get; set; }
    public decimal Total { get; set; }
    public string ItemsJson { get; set; } = "[]";
    public Guid? LinkedDocumentId { get; set; }
    public DateTime ExternalCreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ImportedAt { get; set; } = DateTime.UtcNow;
}

public class MessageCampaign
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public MessageChannel Channel { get; set; } = MessageChannel.Sms;
    public string Body { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int Recipients { get; set; }
    public int Sent { get; set; }
    public int Failed { get; set; }
}

public class OutboundMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? CampaignId { get; set; }
    public Guid? PartnerId { get; set; }
    public MessageChannel Channel { get; set; }
    public string Address { get; set; } = ""; // phone or email
    public string Body { get; set; } = "";
    public MessageStatus Status { get; set; } = MessageStatus.Queued;
    public string? ProviderId { get; set; }
    public string? Error { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? SentAt { get; set; }
}

public class BankStatement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public BankProvider Provider { get; set; }
    public string ExternalId { get; set; } = "";
    public DateTime OperationDate { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "UAH";
    public string? CounterpartName { get; set; }
    public string? Description { get; set; }
    public bool Matched { get; set; }
    public Guid? MatchedDocumentId { get; set; }
    public DateTime ImportedAt { get; set; } = DateTime.UtcNow;
}

public class TaxInvoice
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public DateTime InvoiceDate { get; set; } = DateTime.UtcNow;
    public Guid? PartnerId { get; set; }
    public Partner? Partner { get; set; }
    public Guid? SourceDocumentId { get; set; }
    public decimal AmountWithoutVat { get; set; }
    public decimal VatAmount { get; set; }
    public decimal TotalWithVat { get; set; }
    public decimal VatRate { get; set; } = 20;
    public bool IsFiscalStock { get; set; } // Ф1
    public string Status { get; set; } = "draft";
    public string? XmlPayload { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class IntegrationSettings
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string NovaPoshtaApiKey { get; set; } = "";
    public string? NovaPoshtaSenderCity { get; set; }
    public string? NovaPoshtaSenderWarehouse { get; set; }
    public string UkrPoshtaToken { get; set; } = "";
    public string SmsProvider { get; set; } = "Mock";
    public string? SmsApiKey { get; set; }
    public string EmailFrom { get; set; } = "noreply@softfortorg.local";
    public string PrivatToken { get; set; } = "";
    public string MonobankToken { get; set; } = "";
    public bool UseMockIntegrations { get; set; } = true;
}
