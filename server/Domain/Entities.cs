using SoftForTorg.Shared;

namespace SoftForTorg.Server.Domain;

public class Company
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Мій магазин";
    public string? LegalName { get; set; }
    public string? TaxId { get; set; }
    public string CurrencyCode { get; set; } = "UAH";
    public string CurrencySymbol { get; set; } = "₴";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Wave 18: first-run onboarding completed.</summary>
    public bool OnboardingCompleted { get; set; }
}

public class AccountingCenter
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Company? Company { get; set; }
    public string Name { get; set; } = "";
    public string Code { get; set; } = "MAIN";
    public bool IsWarehouse { get; set; }
    public bool IsActive { get; set; } = true;
    public ICollection<Warehouse> Warehouses { get; set; } = new List<Warehouse>();
}

public class Warehouse
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AccountingCenterId { get; set; }
    public AccountingCenter? AccountingCenter { get; set; }
    public string Name { get; set; } = "Основний склад";
    public bool IsDefault { get; set; } = true;
}

public class Role
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string PermissionsJson { get; set; } = "[]";
    public ICollection<User> Users { get; set; } = new List<User>();
}

public class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Login { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public Guid RoleId { get; set; }
    public Role? Role { get; set; }
    public Guid? DefaultAccountingCenterId { get; set; }
    public AccountingCenter? DefaultAccountingCenter { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Wave 18: force password change (demo / admin flag).</summary>
    public bool MustChangePassword { get; set; }
    /// <summary>Wave 18: bump to invalidate all JWTs for this user.</summary>
    public int TokenVersion { get; set; }
    /// <summary>Wave 31: TOTP 2FA enabled.</summary>
    public bool TotpEnabled { get; set; }
    /// <summary>Wave 31: protected base32 secret (SecretProtector).</summary>
    public string? TotpSecret { get; set; }
    /// <summary>Wave 32: JSON array of BCrypt-hashed one-time recovery codes.</summary>
    public string? TotpRecoveryHashesJson { get; set; }
    /// <summary>Wave 37: last successful login (UTC).</summary>
    public DateTime? LastLoginAt { get; set; }
    public ICollection<WebAuthnCredential> WebAuthnCredentials { get; set; } = new List<WebAuthnCredential>();
}

/// <summary>Wave 33: WebAuthn / passkey credential.</summary>
public class WebAuthnCredential
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public User? User { get; set; }
    /// <summary>Base64url credential id.</summary>
    public string CredentialId { get; set; } = "";
    /// <summary>Base64 public key (COSE / Fido2 format as stored by library).</summary>
    public string PublicKey { get; set; } = "";
    public long SignatureCounter { get; set; }
    public string? CredType { get; set; }
    public string? Nickname { get; set; }
    public string? AaGuid { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastUsedAt { get; set; }
}

public class ProductType
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string? ParentPath { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Product
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? ProductTypeId { get; set; }
    public ProductType? ProductType { get; set; }
    public string Name { get; set; } = "";
    public string? Article { get; set; }
    public string? Description { get; set; }
    public string Unit { get; set; } = "шт";
    public string? Barcode { get; set; }
    public decimal PurchasePrice { get; set; }
    public decimal RetailPrice { get; set; }
    public decimal? WholesalePrice { get; set; }
    public bool IsService { get; set; }
    public bool IsWeighted { get; set; }
    /// <summary>Хвиля 16: продаж вимагає серійні номери (1 на одиницю).</summary>
    public bool RequiresSerial { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<WholesaleTier> WholesaleTiers { get; set; } = new List<WholesaleTier>();
    public ICollection<BomComponent> BomComponents { get; set; } = new List<BomComponent>();
}

public class WholesaleTier
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductId { get; set; }
    public Product? Product { get; set; }
    public decimal MinQuantity { get; set; }
    public decimal Price { get; set; }
}

/// <summary>Комплектація: з чого складається готовий товар.</summary>
public class BomComponent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductId { get; set; } // готовий
    public Product? Product { get; set; }
    public Guid ComponentProductId { get; set; }
    public Product? ComponentProduct { get; set; }
    public decimal Quantity { get; set; }
}

public class Partner
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public PartnerKind Kind { get; set; } = PartnerKind.Customer;
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public string? DiscountCardCode { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal BonusBalance { get; set; }
    public bool UseWholesale { get; set; }
    public string? Notes { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Document
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DocumentType Type { get; set; }
    public DocumentStatus Status { get; set; } = DocumentStatus.Draft;
    public string Number { get; set; } = "";
    public DateTime DocumentDate { get; set; } = DateTime.UtcNow;
    public Guid WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    /// <summary>Склад призначення (переміщення / відвантаження з рахунку).</summary>
    public Guid? TargetWarehouseId { get; set; }
    public Warehouse? TargetWarehouse { get; set; }
    public Guid? PartnerId { get; set; }
    public Partner? Partner { get; set; }
    public Guid? CashShiftId { get; set; }
    public CashShift? CashShift { get; set; }
    public Guid? RelatedDocumentId { get; set; }
    public Document? RelatedDocument { get; set; }
    public Guid CreatedByUserId { get; set; }
    public User? CreatedByUser { get; set; }
    public Guid? PostedByUserId { get; set; }
    public DateTime? PostedAt { get; set; }
    public string? Comment { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal PaidCash { get; set; }
    public decimal PaidCard { get; set; }
    public decimal PaidBonus { get; set; }
    public decimal PaidGiftCert { get; set; }
    public PaymentMethod? PaymentMethod { get; set; }
    public InvoiceStage? InvoiceStage { get; set; }
    public bool IsWholesale { get; set; }
    public decimal BonusEarned { get; set; }
    public FiscalStatus FiscalStatus { get; set; } = FiscalStatus.None;
    public string? FiscalReceiptId { get; set; }
    public string? FiscalFiscalNumber { get; set; }
    public ICollection<DocumentLine> Lines { get; set; } = new List<DocumentLine>();
}

public class DocumentLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DocumentId { get; set; }
    public Document? Document { get; set; }
    public Guid ProductId { get; set; }
    public Product? Product { get; set; }
    public decimal Quantity { get; set; }
    public decimal ShippedQuantity { get; set; }
    public decimal Price { get; set; }
    public decimal PurchasePrice { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal Amount { get; set; }
    public int LineNo { get; set; }
    /// <summary>JSON масив серійників для рядка (хвиля 16).</summary>
    public string? SerialsJson { get; set; }
    /// <summary>Облікова к-сть на момент інвентаризації (хвиля 17).</summary>
    public decimal? BookQuantity { get; set; }
}

/// <summary>Хвиля 15: відкладений чек на сервері.</summary>
public class HeldReceipt
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ClientKey { get; set; } = "";
    public Guid UserId { get; set; }
    public Guid? WarehouseId { get; set; }
    public Guid? PartnerId { get; set; }
    public string PayloadJson { get; set; } = "{}";
    public string? Label { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ExpiresAt { get; set; }
}

/// <summary>Хвиля 16: касова книга / інкасація.</summary>
public class CashBookEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AccountingCenterId { get; set; }
    public AccountingCenter? AccountingCenter { get; set; }
    public DateTime EntryDate { get; set; } = DateTime.UtcNow;
    public string Kind { get; set; } = "in"; // in | out | collection
    public decimal Amount { get; set; }
    public string Description { get; set; } = "";
    public Guid? RelatedDocumentId { get; set; }
    public Guid UserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Хвиля 16: взаєморозрахунок з партнером.</summary>
public class PartnerSettlement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PartnerId { get; set; }
    public Partner? Partner { get; set; }
    public decimal Amount { get; set; }
    public string Kind { get; set; } = "from_customer"; // from_customer | to_supplier
    public string? Comment { get; set; }
    public Guid? RelatedDocumentId { get; set; }
    public Guid UserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class StockBalance
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    public Guid ProductId { get; set; }
    public Product? Product { get; set; }
    public decimal Quantity { get; set; }
    public decimal ReservedQuantity { get; set; }
    public decimal AvgPurchasePrice { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public decimal Available => Quantity - ReservedQuantity;
}

public class StockMovement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WarehouseId { get; set; }
    public Guid ProductId { get; set; }
    public Guid DocumentId { get; set; }
    public Guid? DocumentLineId { get; set; }
    public StockMovementKind Kind { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
}

public class CashShift
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AccountingCenterId { get; set; }
    public AccountingCenter? AccountingCenter { get; set; }
    public Guid OpenedByUserId { get; set; }
    public User? OpenedByUser { get; set; }
    public Guid? ClosedByUserId { get; set; }
    public DateTime OpenedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ClosedAt { get; set; }
    public decimal OpeningCash { get; set; }
    public decimal ClosingCash { get; set; }
    public bool IsOpen { get; set; } = true;
}

public class PromoRule
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public PromoKind Kind { get; set; } = PromoKind.PercentOff;
    public decimal Value { get; set; }
    public Guid? ProductId { get; set; }
    public Guid? ProductTypeId { get; set; }
    public decimal? MinQuantity { get; set; }
    public DateTime? ValidFrom { get; set; }
    public DateTime? ValidTo { get; set; }
    public bool IsActive { get; set; } = true;
}

public class GiftCertificate
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = "";
    public decimal InitialAmount { get; set; }
    public decimal Balance { get; set; }
    public GiftCertStatus Status { get; set; } = GiftCertStatus.Active;
    public DateTime? ExpiresAt { get; set; }
    public Guid? SoldInDocumentId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class BonusLedger
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PartnerId { get; set; }
    public Partner? Partner { get; set; }
    public Guid? DocumentId { get; set; }
    public decimal Amount { get; set; }
    public string Reason { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class OfflineQueueItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ClientKey { get; set; } = ""; // idempotency
    public string PayloadJson { get; set; } = "";
    public Guid? UserId { get; set; }
    public OfflineQueueStatus Status { get; set; } = OfflineQueueStatus.Pending;
    public string? Error { get; set; }
    public Guid? ResultDocumentId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ProcessedAt { get; set; }
}

public class PrroSettings
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public bool Enabled { get; set; }
    public string Provider { get; set; } = "Mock"; // Mock | Checkbox
    public string? LicenseKey { get; set; }
    public string? CashierName { get; set; }
    public string? PointName { get; set; }
    public bool AutoFiscalizeSales { get; set; } = true;
    public decimal BonusPercent { get; set; } = 1; // % нарахування бонусів
    /// <summary>Хвиля 8: Checkbox API base (default https://api.checkbox.in.ua/api/v1).</summary>
    public string? ApiBaseUrl { get; set; }
    /// <summary>true = реальний HTTP до Checkbox; false = локальна симуляція payload.</summary>
    public bool LiveMode { get; set; }
    public string? CashierPin { get; set; }
    /// <summary>Хвиля 9: логін касира Checkbox (signin).</summary>
    public string? CashierLogin { get; set; }
    /// <summary>
    /// Хвиля 19: у Live mode при помилці фіскалізації відкотити продаж (не показувати «успіх»).
    /// За замовчуванням true — безпечніше для бойового/sandbox.
    /// </summary>
    public bool BlockSaleOnFiscalFail { get; set; } = true;
}

public class FiscalReceipt
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DocumentId { get; set; }
    public Document? Document { get; set; }
    public FiscalStatus Status { get; set; }
    public string? Provider { get; set; }
    public string? ExternalId { get; set; }
    public string? FiscalNumber { get; set; }
    public string? QrUrl { get; set; }
    public string? RawResponse { get; set; }
    public string? Error { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class AuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? UserId { get; set; }
    public string Action { get; set; } = "";
    public string EntityType { get; set; } = "";
    public string? EntityId { get; set; }
    public string? Details { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class SequenceCounter
{
    public string Name { get; set; } = "";
    public int Value { get; set; }
}

public class SchemaMeta
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}

/// <summary>Історія змін цін картки товару (хвиля 7).</summary>
public class PriceHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductId { get; set; }
    public Product? Product { get; set; }
    public decimal? OldPurchase { get; set; }
    public decimal? NewPurchase { get; set; }
    public decimal? OldRetail { get; set; }
    public decimal? NewRetail { get; set; }
    public decimal? OldWholesale { get; set; }
    public decimal? NewWholesale { get; set; }
    public string Source { get; set; } = "manual"; // manual | bulk | import
    public Guid? UserId { get; set; }
    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Ключ-значення системних налаштувань (автобекап тощо).</summary>
public class AppSetting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}

/// <summary>Хвиля 13: каса/станція (POS terminal) у мережі.</summary>
public class CashierStation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public Guid? AccountingCenterId { get; set; }
    public AccountingCenter? AccountingCenter { get; set; }
    public string? AgentUrl { get; set; }
    public string? HostName { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastSeenAt { get; set; }
    public string? LastUserLogin { get; set; }
}
