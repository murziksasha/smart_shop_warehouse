using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Domain;

namespace SoftForTorg.Server.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<AccountingCenter> AccountingCenters => Set<AccountingCenter>();
    public DbSet<Warehouse> Warehouses => Set<Warehouse>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<User> Users => Set<User>();
    public DbSet<WebAuthnCredential> WebAuthnCredentials => Set<WebAuthnCredential>();
    public DbSet<ProductType> ProductTypes => Set<ProductType>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<WholesaleTier> WholesaleTiers => Set<WholesaleTier>();
    public DbSet<BomComponent> BomComponents => Set<BomComponent>();
    public DbSet<Partner> Partners => Set<Partner>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentLine> DocumentLines => Set<DocumentLine>();
    public DbSet<StockBalance> StockBalances => Set<StockBalance>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<CashShift> CashShifts => Set<CashShift>();
    public DbSet<PromoRule> PromoRules => Set<PromoRule>();
    public DbSet<GiftCertificate> GiftCertificates => Set<GiftCertificate>();
    public DbSet<BonusLedger> BonusLedgers => Set<BonusLedger>();
    public DbSet<OfflineQueueItem> OfflineQueue => Set<OfflineQueueItem>();
    public DbSet<PrroSettings> PrroSettings => Set<PrroSettings>();
    public DbSet<FiscalReceipt> FiscalReceipts => Set<FiscalReceipt>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<SequenceCounter> SequenceCounters => Set<SequenceCounter>();
    public DbSet<SchemaMeta> SchemaMeta => Set<SchemaMeta>();
    public DbSet<PriceHistory> PriceHistories => Set<PriceHistory>();
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();
    public DbSet<CashierStation> CashierStations => Set<CashierStation>();
    public DbSet<HeldReceipt> HeldReceipts => Set<HeldReceipt>();
    public DbSet<CashBookEntry> CashBookEntries => Set<CashBookEntry>();
    public DbSet<PartnerSettlement> PartnerSettlements => Set<PartnerSettlement>();

    // Wave 3
    public DbSet<StorageLocation> StorageLocations => Set<StorageLocation>();
    public DbSet<ProductLocation> ProductLocations => Set<ProductLocation>();
    public DbSet<SerialNumber> SerialNumbers => Set<SerialNumber>();
    public DbSet<RepairTicket> RepairTickets => Set<RepairTicket>();
    public DbSet<RepairPart> RepairParts => Set<RepairPart>();
    public DbSet<TechCard> TechCards => Set<TechCard>();
    public DbSet<TechCardLine> TechCardLines => Set<TechCardLine>();
    public DbSet<ProductionOrder> ProductionOrders => Set<ProductionOrder>();
    public DbSet<PayrollRule> PayrollRules => Set<PayrollRule>();
    public DbSet<PayrollPeriod> PayrollPeriods => Set<PayrollPeriod>();
    public DbSet<PayrollLine> PayrollLines => Set<PayrollLine>();
    public DbSet<StockLimit> StockLimits => Set<StockLimit>();
    public DbSet<Shipment> Shipments => Set<Shipment>();
    public DbSet<MarketplaceConnection> MarketplaceConnections => Set<MarketplaceConnection>();
    public DbSet<MarketplaceOrder> MarketplaceOrders => Set<MarketplaceOrder>();
    public DbSet<MessageCampaign> MessageCampaigns => Set<MessageCampaign>();
    public DbSet<OutboundMessage> OutboundMessages => Set<OutboundMessage>();
    public DbSet<BankStatement> BankStatements => Set<BankStatement>();
    public DbSet<TaxInvoice> TaxInvoices => Set<TaxInvoice>();
    public DbSet<IntegrationSettings> IntegrationSettings => Set<IntegrationSettings>();

    // Wave 4
    public DbSet<ClosedPeriod> ClosedPeriods => Set<ClosedPeriod>();
    public DbSet<PrintTemplate> PrintTemplates => Set<PrintTemplate>();
    public DbSet<AppNotification> Notifications => Set<AppNotification>();
    public DbSet<InventoryOfflineBatch> InventoryOfflineBatches => Set<InventoryOfflineBatch>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WebAuthnCredential>(e =>
        {
            e.HasIndex(x => x.CredentialId).IsUnique();
            e.HasIndex(x => x.UserId);
            e.Property(x => x.CredentialId).HasMaxLength(512);
            e.Property(x => x.Nickname).HasMaxLength(128);
            e.HasOne(x => x.User).WithMany(u => u.WebAuthnCredentials).HasForeignKey(x => x.UserId);
        });
        modelBuilder.Entity<User>(e =>
        {
            e.HasIndex(x => x.Login).IsUnique();
            e.Property(x => x.Login).HasMaxLength(64);
            e.Property(x => x.DisplayName).HasMaxLength(128);
        });
        modelBuilder.Entity<Role>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(32);
        });
        modelBuilder.Entity<Product>(e =>
        {
            e.HasIndex(x => x.Barcode);
            e.HasIndex(x => x.Article);
            e.Property(x => x.Name).HasMaxLength(512);
            e.Property(x => x.PurchasePrice).HasPrecision(18, 4);
            e.Property(x => x.RetailPrice).HasPrecision(18, 4);
            e.Property(x => x.WholesalePrice).HasPrecision(18, 4);
        });
        modelBuilder.Entity<WholesaleTier>(e =>
        {
            e.HasIndex(x => new { x.ProductId, x.MinQuantity });
            e.Property(x => x.MinQuantity).HasPrecision(18, 4);
            e.Property(x => x.Price).HasPrecision(18, 4);
        });
        modelBuilder.Entity<BomComponent>(e =>
        {
            e.HasIndex(x => new { x.ProductId, x.ComponentProductId }).IsUnique();
            e.Property(x => x.Quantity).HasPrecision(18, 4);
            e.HasOne(x => x.ComponentProduct).WithMany().HasForeignKey(x => x.ComponentProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Partner>(e =>
        {
            e.HasIndex(x => x.DiscountCardCode);
            e.Property(x => x.DiscountPercent).HasPrecision(9, 4);
            e.Property(x => x.BonusBalance).HasPrecision(18, 4);
        });
        modelBuilder.Entity<Document>(e =>
        {
            e.HasIndex(x => new { x.Type, x.Number });
            e.Property(x => x.Number).HasMaxLength(32);
            e.Property(x => x.TotalAmount).HasPrecision(18, 4);
            e.Property(x => x.DiscountAmount).HasPrecision(18, 4);
            e.Property(x => x.PaidCash).HasPrecision(18, 4);
            e.Property(x => x.PaidCard).HasPrecision(18, 4);
            e.Property(x => x.PaidBonus).HasPrecision(18, 4);
            e.Property(x => x.PaidGiftCert).HasPrecision(18, 4);
            e.Property(x => x.BonusEarned).HasPrecision(18, 4);
            e.HasOne(x => x.TargetWarehouse).WithMany().HasForeignKey(x => x.TargetWarehouseId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<DocumentLine>(e =>
        {
            e.Property(x => x.Quantity).HasPrecision(18, 4);
            e.Property(x => x.ShippedQuantity).HasPrecision(18, 4);
            e.Property(x => x.Price).HasPrecision(18, 4);
            e.Property(x => x.PurchasePrice).HasPrecision(18, 4);
            e.Property(x => x.DiscountPercent).HasPrecision(9, 4);
            e.Property(x => x.Amount).HasPrecision(18, 4);
            e.Property(x => x.BookQuantity).HasPrecision(18, 4);
        });
        modelBuilder.Entity<StockBalance>(e =>
        {
            e.HasIndex(x => new { x.WarehouseId, x.ProductId }).IsUnique();
            e.Property(x => x.Quantity).HasPrecision(18, 4);
            e.Property(x => x.ReservedQuantity).HasPrecision(18, 4);
            e.Property(x => x.AvgPurchasePrice).HasPrecision(18, 4);
            e.Ignore(x => x.Available);
        });
        modelBuilder.Entity<StockMovement>(e =>
        {
            e.HasIndex(x => x.DocumentId);
            e.HasIndex(x => new { x.WarehouseId, x.ProductId, x.OccurredAt });
            e.Property(x => x.Quantity).HasPrecision(18, 4);
            e.Property(x => x.UnitCost).HasPrecision(18, 4);
        });
        modelBuilder.Entity<GiftCertificate>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(32);
            e.Property(x => x.InitialAmount).HasPrecision(18, 4);
            e.Property(x => x.Balance).HasPrecision(18, 4);
        });
        modelBuilder.Entity<PromoRule>(e =>
        {
            e.Property(x => x.Value).HasPrecision(18, 4);
            e.Property(x => x.MinQuantity).HasPrecision(18, 4);
        });
        modelBuilder.Entity<BonusLedger>(e =>
        {
            e.Property(x => x.Amount).HasPrecision(18, 4);
            e.HasIndex(x => x.PartnerId);
        });
        modelBuilder.Entity<OfflineQueueItem>(e =>
        {
            e.HasIndex(x => x.ClientKey).IsUnique();
            e.HasIndex(x => x.Status);
        });
        modelBuilder.Entity<SequenceCounter>(e =>
        {
            e.HasKey(x => x.Name);
            e.Property(x => x.Name).HasMaxLength(64);
        });
        modelBuilder.Entity<SchemaMeta>(e =>
        {
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(64);
        });
        modelBuilder.Entity<AppSetting>(e =>
        {
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(128);
            e.Property(x => x.Value).HasMaxLength(2048);
        });
        modelBuilder.Entity<PriceHistory>(e =>
        {
            e.HasIndex(x => x.ProductId);
            e.HasIndex(x => x.ChangedAt);
            e.Property(x => x.OldPurchase).HasPrecision(18, 4);
            e.Property(x => x.NewPurchase).HasPrecision(18, 4);
            e.Property(x => x.OldRetail).HasPrecision(18, 4);
            e.Property(x => x.NewRetail).HasPrecision(18, 4);
            e.Property(x => x.OldWholesale).HasPrecision(18, 4);
            e.Property(x => x.NewWholesale).HasPrecision(18, 4);
            e.Property(x => x.Source).HasMaxLength(32);
        });
        modelBuilder.Entity<CashierStation>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(32);
            e.Property(x => x.Name).HasMaxLength(128);
            e.Property(x => x.AgentUrl).HasMaxLength(256);
            e.Property(x => x.HostName).HasMaxLength(128);
        });
        modelBuilder.Entity<HeldReceipt>(e =>
        {
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => x.ClientKey);
            e.Property(x => x.ClientKey).HasMaxLength(64);
            e.Property(x => x.Label).HasMaxLength(128);
        });
        modelBuilder.Entity<CashBookEntry>(e =>
        {
            e.HasIndex(x => x.AccountingCenterId);
            e.HasIndex(x => x.EntryDate);
            e.Property(x => x.Kind).HasMaxLength(32);
            e.Property(x => x.Amount).HasPrecision(18, 4);
            e.Property(x => x.Description).HasMaxLength(512);
        });
        modelBuilder.Entity<PartnerSettlement>(e =>
        {
            e.HasIndex(x => x.PartnerId);
            e.Property(x => x.Kind).HasMaxLength(32);
            e.Property(x => x.Amount).HasPrecision(18, 4);
            e.Property(x => x.Comment).HasMaxLength(512);
        });
        modelBuilder.Entity<AccountingCenter>(e => e.HasIndex(x => x.Code).IsUnique());

        modelBuilder.Entity<StorageLocation>(e =>
        {
            e.HasIndex(x => new { x.WarehouseId, x.Code }).IsUnique();
            e.Property(x => x.Code).HasMaxLength(32);
        });
        modelBuilder.Entity<ProductLocation>(e =>
        {
            e.HasIndex(x => new { x.WarehouseId, x.ProductId, x.StorageLocationId }).IsUnique();
            e.Property(x => x.Quantity).HasPrecision(18, 4);
        });
        modelBuilder.Entity<SerialNumber>(e =>
        {
            e.HasIndex(x => x.Serial).IsUnique();
            e.Property(x => x.Serial).HasMaxLength(128);
        });
        modelBuilder.Entity<RepairTicket>(e =>
        {
            e.HasIndex(x => x.Number).IsUnique();
            e.Property(x => x.PartsCost).HasPrecision(18, 4);
            e.Property(x => x.LaborCost).HasPrecision(18, 4);
            e.Property(x => x.TotalCost).HasPrecision(18, 4);
        });
        modelBuilder.Entity<RepairPart>(e =>
        {
            e.Property(x => x.Quantity).HasPrecision(18, 4);
            e.Property(x => x.UnitCost).HasPrecision(18, 4);
        });
        modelBuilder.Entity<TechCardLine>(e =>
        {
            e.Property(x => x.Quantity).HasPrecision(18, 4);
            e.HasOne(x => x.MaterialProduct).WithMany().HasForeignKey(x => x.MaterialProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ProductionOrder>(e =>
        {
            e.HasIndex(x => x.Number).IsUnique();
            e.Property(x => x.PlannedQty).HasPrecision(18, 4);
            e.Property(x => x.ProducedQty).HasPrecision(18, 4);
            e.Property(x => x.MaterialCost).HasPrecision(18, 4);
        });
        modelBuilder.Entity<PayrollRule>(e =>
        {
            e.Property(x => x.BaseSalary).HasPrecision(18, 4);
            e.Property(x => x.SalePercent).HasPrecision(9, 4);
            e.Property(x => x.ProfitPercent).HasPrecision(9, 4);
        });
        modelBuilder.Entity<PayrollLine>(e =>
        {
            e.Property(x => x.SalesAmount).HasPrecision(18, 4);
            e.Property(x => x.ProfitAmount).HasPrecision(18, 4);
            e.Property(x => x.BaseSalary).HasPrecision(18, 4);
            e.Property(x => x.Bonus).HasPrecision(18, 4);
            e.Property(x => x.Total).HasPrecision(18, 4);
        });
        modelBuilder.Entity<StockLimit>(e =>
        {
            e.HasIndex(x => new { x.WarehouseId, x.ProductId }).IsUnique();
            e.Property(x => x.MinQty).HasPrecision(18, 4);
            e.Property(x => x.MaxQty).HasPrecision(18, 4);
        });
        modelBuilder.Entity<Shipment>(e =>
        {
            e.HasIndex(x => x.Ttn);
            e.Property(x => x.DeclaredValue).HasPrecision(18, 4);
            e.Property(x => x.WeightKg).HasPrecision(18, 4);
        });
        modelBuilder.Entity<MarketplaceOrder>(e =>
        {
            e.HasIndex(x => new { x.ConnectionId, x.ExternalId }).IsUnique();
            e.Property(x => x.Total).HasPrecision(18, 4);
        });
        modelBuilder.Entity<BankStatement>(e =>
        {
            e.HasIndex(x => new { x.Provider, x.ExternalId }).IsUnique();
            e.Property(x => x.Amount).HasPrecision(18, 4);
        });
        modelBuilder.Entity<TaxInvoice>(e =>
        {
            e.HasIndex(x => x.Number);
            e.Property(x => x.AmountWithoutVat).HasPrecision(18, 4);
            e.Property(x => x.VatAmount).HasPrecision(18, 4);
            e.Property(x => x.TotalWithVat).HasPrecision(18, 4);
            e.Property(x => x.VatRate).HasPrecision(9, 4);
        });

        modelBuilder.Entity<ClosedPeriod>(e =>
        {
            e.HasIndex(x => x.PeriodTo);
        });
        modelBuilder.Entity<PrintTemplate>(e =>
        {
            e.HasIndex(x => new { x.Code, x.IsDefault });
            e.Property(x => x.Code).HasMaxLength(32);
            e.Property(x => x.Name).HasMaxLength(128);
        });
        modelBuilder.Entity<AppNotification>(e =>
        {
            e.HasIndex(x => x.IsRead);
            e.HasIndex(x => x.CreatedAt);
        });
        modelBuilder.Entity<InventoryOfflineBatch>(e =>
        {
            e.HasIndex(x => x.ClientKey).IsUnique();
            e.HasIndex(x => x.Status);
        });
    }
}
