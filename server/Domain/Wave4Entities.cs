namespace SoftForTorg.Server.Domain;

public class ClosedPeriod
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime PeriodFrom { get; set; }
    public DateTime PeriodTo { get; set; }
    public Guid ClosedByUserId { get; set; }
    public DateTime ClosedAt { get; set; } = DateTime.UtcNow;
    public string? Comment { get; set; }
    public int DocumentsCount { get; set; }
}

public class PrintTemplate
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = ""; // receipt | label | invoice | price_tag
    public string Name { get; set; } = "";
    public string Body { get; set; } = ""; // text/HTML with {{placeholders}}
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class AppNotification
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Kind { get; set; } = "info"; // info | warn | error | low_stock
    public string Title { get; set; } = "";
    public string? Body { get; set; }
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? Link { get; set; }
}

public class InventoryOfflineBatch
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ClientKey { get; set; } = "";
    public Guid WarehouseId { get; set; }
    public string PayloadJson { get; set; } = "[]";
    public string Status { get; set; } = "pending"; // pending | posted | failed
    public Guid? ResultDocumentId { get; set; }
    public string? Error { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ProcessedAt { get; set; }
}
