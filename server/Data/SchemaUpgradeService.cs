using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SoftForTorg.Server.Domain;

namespace SoftForTorg.Server.Data;

/// <summary>
/// Хвиля 8: неруйнівне оновлення схеми (CREATE TABLE / ADD COLUMN) без EnsureDeleted.
/// Працює для SQLite та PostgreSQL (діалект підбирається за provider).
/// </summary>
public class SchemaUpgradeService(
    AppDbContext db,
    IConfiguration config,
    ILogger<SchemaUpgradeService> log,
    IServiceProvider services)
{
    public const string TargetVersion = "24";

    public async Task RunWithStartupLockAsync(Func<Task> action)
    {
        var provider = config["Database:Provider"] ?? "Sqlite";
        var isPg = string.Equals(provider, "PostgreSQL", StringComparison.OrdinalIgnoreCase);
        if (!isPg)
        {
            await action();
            return;
        }

        const long lockId = 87451234;
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_lock({0});", lockId);
        try
        {
            await action();
        }
        finally
        {
            try { await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_unlock({0});", lockId); }
            catch (Exception ex) { log.LogWarning(ex, "pg_advisory_unlock failed"); }
        }
    }

    public async Task UpgradeAsync()
    {
        var provider = config["Database:Provider"] ?? "Sqlite";
        var isPg = string.Equals(provider, "PostgreSQL", StringComparison.OrdinalIgnoreCase);

        // Wave 14: snapshot before schema changes (SQLite only)
        if (!isPg)
        {
            try
            {
                var current = await db.SchemaMeta.AsNoTracking()
                    .Where(s => s.Key == "version")
                    .Select(s => s.Value)
                    .FirstOrDefaultAsync();
                if (current is not null && current != TargetVersion)
                {
                    var backups = services.GetService<SoftForTorg.Server.Services.BackupService>();
                    if (backups is not null)
                    {
                        var info = await backups.CreatePreUpgradeAsync();
                        log.LogInformation("Pre-upgrade backup: {File} (from schema {From})", info.FileName, current);
                    }
                }
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Pre-upgrade backup skipped");
            }
        }

        await db.Database.EnsureCreatedAsync();

        if (isPg)
            await UpgradePostgresAsync();
        else
            await UpgradeSqliteAsync();

        await EnsureSchemaMetaAsync();
        log.LogInformation("Schema upgrade complete → v{Version}", TargetVersion);
    }

    private async Task UpgradeSqliteAsync()
    {
        // Таблиці хвилі 7–8 (idempotent)
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "PriceHistories" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_PriceHistories" PRIMARY KEY,
                "ProductId" TEXT NOT NULL,
                "OldPurchase" TEXT NULL,
                "NewPurchase" TEXT NULL,
                "OldRetail" TEXT NULL,
                "NewRetail" TEXT NULL,
                "OldWholesale" TEXT NULL,
                "NewWholesale" TEXT NULL,
                "Source" TEXT NOT NULL,
                "UserId" TEXT NULL,
                "ChangedAt" TEXT NOT NULL,
                FOREIGN KEY ("ProductId") REFERENCES "Products" ("Id") ON DELETE CASCADE
            );
            """);
        await ExecIgnoreAsync("""CREATE INDEX IF NOT EXISTS "IX_PriceHistories_ProductId" ON "PriceHistories" ("ProductId");""");
        await ExecIgnoreAsync("""CREATE INDEX IF NOT EXISTS "IX_PriceHistories_ChangedAt" ON "PriceHistories" ("ChangedAt");""");

        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "AppSettings" (
                "Key" TEXT NOT NULL CONSTRAINT "PK_AppSettings" PRIMARY KEY,
                "Value" TEXT NOT NULL
            );
            """);

        // Нові колонки PrroSettings (хвиля 8)
        await AddColumnIfMissingSqliteAsync("PrroSettings", "ApiBaseUrl", "TEXT NULL");
        await AddColumnIfMissingSqliteAsync("PrroSettings", "LiveMode", "INTEGER NOT NULL DEFAULT 0");
        await AddColumnIfMissingSqliteAsync("PrroSettings", "CashierPin", "TEXT NULL");
        await AddColumnIfMissingSqliteAsync("PrroSettings", "CashierLogin", "TEXT NULL");

        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "CashierStations" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_CashierStations" PRIMARY KEY,
                "Code" TEXT NOT NULL,
                "Name" TEXT NOT NULL,
                "AccountingCenterId" TEXT NULL,
                "AgentUrl" TEXT NULL,
                "HostName" TEXT NULL,
                "IsActive" INTEGER NOT NULL,
                "CreatedAt" TEXT NOT NULL,
                "LastSeenAt" TEXT NULL,
                "LastUserLogin" TEXT NULL
            );
            """);
        await ExecIgnoreAsync("""CREATE UNIQUE INDEX IF NOT EXISTS "IX_CashierStations_Code" ON "CashierStations" ("Code");""");

        await AddColumnIfMissingSqliteAsync("Products", "RequiresSerial", "INTEGER NOT NULL DEFAULT 0");
        await AddColumnIfMissingSqliteAsync("DocumentLines", "SerialsJson", "TEXT NULL");

        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "HeldReceipts" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_HeldReceipts" PRIMARY KEY,
                "ClientKey" TEXT NOT NULL,
                "UserId" TEXT NOT NULL,
                "WarehouseId" TEXT NULL,
                "PartnerId" TEXT NULL,
                "PayloadJson" TEXT NOT NULL,
                "Label" TEXT NULL,
                "CreatedAt" TEXT NOT NULL,
                "ExpiresAt" TEXT NULL
            );
            """);
        await ExecIgnoreAsync("""CREATE INDEX IF NOT EXISTS "IX_HeldReceipts_UserId" ON "HeldReceipts" ("UserId");""");

        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "CashBookEntries" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_CashBookEntries" PRIMARY KEY,
                "AccountingCenterId" TEXT NOT NULL,
                "EntryDate" TEXT NOT NULL,
                "Kind" TEXT NOT NULL,
                "Amount" TEXT NOT NULL,
                "Description" TEXT NOT NULL,
                "RelatedDocumentId" TEXT NULL,
                "UserId" TEXT NOT NULL,
                "CreatedAt" TEXT NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "PartnerSettlements" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_PartnerSettlements" PRIMARY KEY,
                "PartnerId" TEXT NOT NULL,
                "Amount" TEXT NOT NULL,
                "Kind" TEXT NOT NULL,
                "Comment" TEXT NULL,
                "RelatedDocumentId" TEXT NULL,
                "UserId" TEXT NOT NULL,
                "CreatedAt" TEXT NOT NULL
            );
            """);

        // Wave 17
        await AddColumnIfMissingSqliteAsync("DocumentLines", "BookQuantity", "TEXT NULL");

        // Wave 19 pilot fiscal
        await AddColumnIfMissingSqliteAsync("PrroSettings", "BlockSaleOnFiscalFail", "INTEGER NOT NULL DEFAULT 1");

        // Wave 18 security
        await AddColumnIfMissingSqliteAsync("Users", "MustChangePassword", "INTEGER NOT NULL DEFAULT 0");
        await AddColumnIfMissingSqliteAsync("Users", "TokenVersion", "INTEGER NOT NULL DEFAULT 0");
        await AddColumnIfMissingSqliteAsync("Companies", "OnboardingCompleted", "INTEGER NOT NULL DEFAULT 0");

        // Wave 31 TOTP 2FA
        await AddColumnIfMissingSqliteAsync("Users", "TotpEnabled", "INTEGER NOT NULL DEFAULT 0");
        await AddColumnIfMissingSqliteAsync("Users", "TotpSecret", "TEXT NULL");
        // Wave 32 recovery codes
        await AddColumnIfMissingSqliteAsync("Users", "TotpRecoveryHashesJson", "TEXT NULL");

        // Wave 33 WebAuthn
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "WebAuthnCredentials" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_WebAuthnCredentials" PRIMARY KEY,
                "UserId" TEXT NOT NULL,
                "CredentialId" TEXT NOT NULL,
                "PublicKey" TEXT NOT NULL,
                "SignatureCounter" INTEGER NOT NULL DEFAULT 0,
                "CredType" TEXT NULL,
                "Nickname" TEXT NULL,
                "AaGuid" TEXT NULL,
                "CreatedAt" TEXT NOT NULL,
                "LastUsedAt" TEXT NULL,
                FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE CASCADE
            );
            """);
        await ExecIgnoreAsync("""CREATE UNIQUE INDEX IF NOT EXISTS "IX_WebAuthnCredentials_CredentialId" ON "WebAuthnCredentials" ("CredentialId");""");
        await ExecIgnoreAsync("""CREATE INDEX IF NOT EXISTS "IX_WebAuthnCredentials_UserId" ON "WebAuthnCredentials" ("UserId");""");

        // Wave 37 sessions
        await AddColumnIfMissingSqliteAsync("Users", "LastLoginAt", "TEXT NULL");

        // Wave 54 audit hardening (v24)
        await AddColumnIfMissingSqliteAsync("OfflineQueue", "UserId", "TEXT NULL");
        await ExecIgnoreAsync("""CREATE UNIQUE INDEX IF NOT EXISTS "IX_CashShifts_OpenCenter" ON "CashShifts" ("AccountingCenterId") WHERE "IsOpen" = 1;""");

        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "ClosedPeriods" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_ClosedPeriods" PRIMARY KEY,
                "PeriodFrom" TEXT NOT NULL,
                "PeriodTo" TEXT NOT NULL,
                "ClosedAt" TEXT NOT NULL,
                "ClosedByUserId" TEXT NOT NULL,
                "Comment" TEXT NULL,
                "DocumentsCount" INTEGER NOT NULL DEFAULT 0
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "PrintTemplates" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_PrintTemplates" PRIMARY KEY,
                "Code" TEXT NOT NULL,
                "Name" TEXT NOT NULL,
                "Body" TEXT NOT NULL,
                "IsDefault" INTEGER NOT NULL DEFAULT 0,
                "UpdatedAt" TEXT NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "Notifications" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_Notifications" PRIMARY KEY,
                "Kind" TEXT NOT NULL,
                "Title" TEXT NOT NULL,
                "Body" TEXT NOT NULL,
                "Link" TEXT NULL,
                "IsRead" INTEGER NOT NULL DEFAULT 0,
                "CreatedAt" TEXT NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "InventoryOfflineBatches" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_InventoryOfflineBatches" PRIMARY KEY,
                "ClientKey" TEXT NOT NULL,
                "WarehouseId" TEXT NOT NULL,
                "DocumentId" TEXT NULL,
                "LinesCount" INTEGER NOT NULL DEFAULT 0,
                "SyncedAt" TEXT NOT NULL,
                "UserId" TEXT NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "StorageLocations" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_StorageLocations" PRIMARY KEY,
                "WarehouseId" TEXT NOT NULL,
                "Code" TEXT NOT NULL,
                "Name" TEXT NOT NULL,
                "Zone" TEXT NULL,
                "IsActive" INTEGER NOT NULL DEFAULT 1
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "ProductLocations" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_ProductLocations" PRIMARY KEY,
                "WarehouseId" TEXT NOT NULL,
                "ProductId" TEXT NOT NULL,
                "StorageLocationId" TEXT NOT NULL,
                "Quantity" TEXT NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "SerialNumbers" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_SerialNumbers" PRIMARY KEY,
                "ProductId" TEXT NOT NULL,
                "WarehouseId" TEXT NOT NULL,
                "Serial" TEXT NOT NULL,
                "Status" INTEGER NOT NULL,
                "WarrantyUntil" TEXT NULL,
                "PartnerId" TEXT NULL,
                "SaleDocumentId" TEXT NULL,
                "SoldAt" TEXT NULL,
                "CreatedAt" TEXT NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "RepairTickets" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_RepairTickets" PRIMARY KEY,
                "Number" TEXT NOT NULL,
                "PartnerId" TEXT NULL,
                "ProductId" TEXT NULL,
                "SerialNumberId" TEXT NULL,
                "SerialText" TEXT NULL,
                "Issue" TEXT NOT NULL,
                "Diagnosis" TEXT NULL,
                "WorkDone" TEXT NULL,
                "Status" INTEGER NOT NULL,
                "UnderWarranty" INTEGER NOT NULL DEFAULT 0,
                "PartsCost" TEXT NOT NULL,
                "LaborCost" TEXT NOT NULL,
                "TotalCost" TEXT NOT NULL,
                "CreatedAt" TEXT NOT NULL,
                "ReadyAt" TEXT NULL,
                "IssuedAt" TEXT NULL,
                "CreatedByUserId" TEXT NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "RepairParts" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_RepairParts" PRIMARY KEY,
                "RepairTicketId" TEXT NOT NULL,
                "ProductId" TEXT NOT NULL,
                "Quantity" TEXT NOT NULL,
                "UnitCost" TEXT NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "TechCards" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_TechCards" PRIMARY KEY,
                "ProductId" TEXT NOT NULL,
                "Name" TEXT NOT NULL,
                "OutputQty" TEXT NOT NULL,
                "IsActive" INTEGER NOT NULL DEFAULT 1
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "TechCardLines" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_TechCardLines" PRIMARY KEY,
                "TechCardId" TEXT NOT NULL,
                "MaterialProductId" TEXT NOT NULL,
                "Quantity" TEXT NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "ProductionOrders" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_ProductionOrders" PRIMARY KEY,
                "Number" TEXT NOT NULL,
                "TechCardId" TEXT NOT NULL,
                "WarehouseId" TEXT NOT NULL,
                "PlannedQty" TEXT NOT NULL,
                "ProducedQty" TEXT NOT NULL,
                "MaterialCost" TEXT NOT NULL,
                "Status" INTEGER NOT NULL,
                "CreatedAt" TEXT NOT NULL,
                "CompletedAt" TEXT NULL,
                "CreatedByUserId" TEXT NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "PayrollRules" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_PayrollRules" PRIMARY KEY,
                "UserId" TEXT NULL,
                "BaseSalary" TEXT NOT NULL,
                "SalePercent" TEXT NOT NULL,
                "ProfitPercent" TEXT NOT NULL,
                "IsActive" INTEGER NOT NULL DEFAULT 1
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "PayrollPeriods" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_PayrollPeriods" PRIMARY KEY,
                "PeriodFrom" TEXT NOT NULL,
                "PeriodTo" TEXT NOT NULL,
                "Status" TEXT NOT NULL,
                "CreatedAt" TEXT NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "PayrollLines" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_PayrollLines" PRIMARY KEY,
                "PayrollPeriodId" TEXT NOT NULL,
                "UserId" TEXT NOT NULL,
                "SalesAmount" TEXT NOT NULL,
                "ProfitAmount" TEXT NOT NULL,
                "BaseSalary" TEXT NOT NULL,
                "Bonus" TEXT NOT NULL,
                "Total" TEXT NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "StockLimits" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_StockLimits" PRIMARY KEY,
                "WarehouseId" TEXT NOT NULL,
                "ProductId" TEXT NOT NULL,
                "MinQty" TEXT NOT NULL,
                "MaxQty" TEXT NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "Shipments" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_Shipments" PRIMARY KEY,
                "Carrier" INTEGER NOT NULL,
                "DocumentId" TEXT NULL,
                "PartnerId" TEXT NULL,
                "TrackingNumber" TEXT NOT NULL,
                "RecipientName" TEXT NOT NULL,
                "RecipientPhone" TEXT NOT NULL,
                "City" TEXT NOT NULL,
                "WarehouseRef" TEXT NOT NULL,
                "Weight" TEXT NOT NULL,
                "DeclaredValue" TEXT NOT NULL,
                "Status" TEXT NOT NULL,
                "CreatedAt" TEXT NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "MarketplaceConnections" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_MarketplaceConnections" PRIMARY KEY,
                "Name" TEXT NOT NULL,
                "Kind" INTEGER NOT NULL,
                "ApiKey" TEXT NULL,
                "ApiSecret" TEXT NULL,
                "ShopId" TEXT NULL,
                "IsActive" INTEGER NOT NULL DEFAULT 1,
                "LastSyncAt" TEXT NULL,
                "LastSyncStatus" TEXT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "MarketplaceOrders" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_MarketplaceOrders" PRIMARY KEY,
                "ConnectionId" TEXT NOT NULL,
                "ExternalOrderId" TEXT NOT NULL,
                "CustomerName" TEXT NOT NULL,
                "CustomerPhone" TEXT NULL,
                "TotalAmount" TEXT NOT NULL,
                "Status" TEXT NOT NULL,
                "ItemsJson" TEXT NOT NULL,
                "LinkedDocumentId" TEXT NULL,
                "ImportedAt" TEXT NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "MessageCampaigns" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_MessageCampaigns" PRIMARY KEY,
                "Name" TEXT NOT NULL,
                "Channel" INTEGER NOT NULL,
                "Template" TEXT NOT NULL,
                "SentCount" INTEGER NOT NULL DEFAULT 0,
                "CreatedAt" TEXT NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "OutboundMessages" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_OutboundMessages" PRIMARY KEY,
                "CampaignId" TEXT NULL,
                "PartnerId" TEXT NULL,
                "Channel" INTEGER NOT NULL,
                "Recipient" TEXT NOT NULL,
                "Body" TEXT NOT NULL,
                "Status" INTEGER NOT NULL,
                "Error" TEXT NULL,
                "CreatedAt" TEXT NOT NULL,
                "SentAt" TEXT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "BankStatements" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_BankStatements" PRIMARY KEY,
                "Provider" INTEGER NOT NULL,
                "ExternalId" TEXT NOT NULL,
                "OperationDate" TEXT NOT NULL,
                "Amount" TEXT NOT NULL,
                "CounterpartName" TEXT NOT NULL,
                "Description" TEXT NULL,
                "Matched" INTEGER NOT NULL DEFAULT 0,
                "MatchedDocumentId" TEXT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "TaxInvoices" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_TaxInvoices" PRIMARY KEY,
                "Number" TEXT NOT NULL,
                "PartnerId" TEXT NULL,
                "SourceDocumentId" TEXT NULL,
                "AmountWithoutVat" TEXT NOT NULL,
                "VatAmount" TEXT NOT NULL,
                "TotalWithVat" TEXT NOT NULL,
                "VatRate" TEXT NOT NULL,
                "IsFiscalStock" INTEGER NOT NULL DEFAULT 1,
                "Status" TEXT NOT NULL,
                "XmlPayload" TEXT NOT NULL,
                "CreatedAt" TEXT NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "IntegrationSettings" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_IntegrationSettings" PRIMARY KEY,
                "NovaPoshtaApiKey" TEXT NULL,
                "SenderCityRef" TEXT NULL,
                "SenderWarehouseRef" TEXT NULL,
                "SenderPhone" TEXT NULL,
                "TurbosmsToken" TEXT NULL,
                "SmsSender" TEXT NULL,
                "TelegramBotToken" TEXT NULL,
                "Privat24MerchantId" TEXT NULL,
                "Privat24Token" TEXT NULL,
                "MonobankToken" TEXT NULL,
                "UseMockIntegrations" INTEGER NOT NULL DEFAULT 1
            );
            """);
    }

    private async Task UpgradePostgresAsync()
    {
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "PriceHistories" (
                "Id" uuid NOT NULL,
                "ProductId" uuid NOT NULL,
                "OldPurchase" numeric NULL,
                "NewPurchase" numeric NULL,
                "OldRetail" numeric NULL,
                "NewRetail" numeric NULL,
                "OldWholesale" numeric NULL,
                "NewWholesale" numeric NULL,
                "Source" character varying(32) NOT NULL,
                "UserId" uuid NULL,
                "ChangedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_PriceHistories" PRIMARY KEY ("Id")
            );
            """);
        await ExecIgnoreAsync("""CREATE INDEX IF NOT EXISTS "IX_PriceHistories_ProductId" ON "PriceHistories" ("ProductId");""");
        await ExecIgnoreAsync("""CREATE INDEX IF NOT EXISTS "IX_PriceHistories_ChangedAt" ON "PriceHistories" ("ChangedAt");""");

        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "AppSettings" (
                "Key" character varying(128) NOT NULL,
                "Value" character varying(2048) NOT NULL,
                CONSTRAINT "PK_AppSettings" PRIMARY KEY ("Key")
            );
            """);

        await AddColumnIfMissingPostgresAsync("PrroSettings", "ApiBaseUrl", "text NULL");
        await AddColumnIfMissingPostgresAsync("PrroSettings", "LiveMode", "boolean NOT NULL DEFAULT false");
        await AddColumnIfMissingPostgresAsync("PrroSettings", "CashierPin", "text NULL");
        await AddColumnIfMissingPostgresAsync("PrroSettings", "CashierLogin", "text NULL");

        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "CashierStations" (
                "Id" uuid NOT NULL,
                "Code" character varying(32) NOT NULL,
                "Name" character varying(128) NOT NULL,
                "AccountingCenterId" uuid NULL,
                "AgentUrl" character varying(256) NULL,
                "HostName" character varying(128) NULL,
                "IsActive" boolean NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "LastSeenAt" timestamp with time zone NULL,
                "LastUserLogin" character varying(64) NULL,
                CONSTRAINT "PK_CashierStations" PRIMARY KEY ("Id")
            );
            """);
        await ExecIgnoreAsync("""CREATE UNIQUE INDEX IF NOT EXISTS "IX_CashierStations_Code" ON "CashierStations" ("Code");""");
        await AddColumnIfMissingPostgresAsync("Products", "RequiresSerial", "boolean NOT NULL DEFAULT false");
        await AddColumnIfMissingPostgresAsync("DocumentLines", "SerialsJson", "text NULL");
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "HeldReceipts" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "ClientKey" character varying(64) NOT NULL,
                "UserId" uuid NOT NULL,
                "WarehouseId" uuid NULL,
                "PartnerId" uuid NULL,
                "PayloadJson" text NOT NULL,
                "Label" character varying(128) NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "ExpiresAt" timestamp with time zone NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "CashBookEntries" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "AccountingCenterId" uuid NOT NULL,
                "EntryDate" timestamp with time zone NOT NULL,
                "Kind" character varying(32) NOT NULL,
                "Amount" numeric NOT NULL,
                "Description" character varying(512) NOT NULL,
                "RelatedDocumentId" uuid NULL,
                "UserId" uuid NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "PartnerSettlements" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "PartnerId" uuid NOT NULL,
                "Amount" numeric NOT NULL,
                "Kind" character varying(32) NOT NULL,
                "Comment" character varying(512) NULL,
                "RelatedDocumentId" uuid NULL,
                "UserId" uuid NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL
            );
            """);

        // Wave 17
        await AddColumnIfMissingPostgresAsync("DocumentLines", "BookQuantity", "numeric NULL");

        // Wave 19 pilot fiscal
        await AddColumnIfMissingPostgresAsync("PrroSettings", "BlockSaleOnFiscalFail", "boolean NOT NULL DEFAULT true");

        // Wave 18 security
        await AddColumnIfMissingPostgresAsync("Users", "MustChangePassword", "boolean NOT NULL DEFAULT false");
        await AddColumnIfMissingPostgresAsync("Users", "TokenVersion", "integer NOT NULL DEFAULT 0");
        await AddColumnIfMissingPostgresAsync("Companies", "OnboardingCompleted", "boolean NOT NULL DEFAULT false");

        // Wave 31 TOTP 2FA
        await AddColumnIfMissingPostgresAsync("Users", "TotpEnabled", "boolean NOT NULL DEFAULT false");
        await AddColumnIfMissingPostgresAsync("Users", "TotpSecret", "text NULL");
        // Wave 32 recovery codes
        await AddColumnIfMissingPostgresAsync("Users", "TotpRecoveryHashesJson", "text NULL");

        // Wave 33 WebAuthn
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "WebAuthnCredentials" (
                "Id" uuid NOT NULL,
                "UserId" uuid NOT NULL,
                "CredentialId" character varying(512) NOT NULL,
                "PublicKey" text NOT NULL,
                "SignatureCounter" bigint NOT NULL DEFAULT 0,
                "CredType" character varying(64) NULL,
                "Nickname" character varying(128) NULL,
                "AaGuid" character varying(64) NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "LastUsedAt" timestamp with time zone NULL,
                CONSTRAINT "PK_WebAuthnCredentials" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_WebAuthnCredentials_Users_UserId" FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE CASCADE
            );
            """);
        await ExecIgnoreAsync("""CREATE UNIQUE INDEX IF NOT EXISTS "IX_WebAuthnCredentials_CredentialId" ON "WebAuthnCredentials" ("CredentialId");""");
        await ExecIgnoreAsync("""CREATE INDEX IF NOT EXISTS "IX_WebAuthnCredentials_UserId" ON "WebAuthnCredentials" ("UserId");""");

        // Wave 37 sessions
        await AddColumnIfMissingPostgresAsync("Users", "LastLoginAt", "timestamp with time zone NULL");

        // Wave 54 audit hardening (v24) + parity indexes
        await AddColumnIfMissingPostgresAsync("OfflineQueue", "UserId", "uuid NULL");
        await ExecIgnoreAsync("""CREATE INDEX IF NOT EXISTS "IX_HeldReceipts_UserId" ON "HeldReceipts" ("UserId");""");
        await ExecIgnoreAsync("""CREATE INDEX IF NOT EXISTS "IX_CashBookEntries_AccountingCenterId" ON "CashBookEntries" ("AccountingCenterId");""");
        await ExecIgnoreAsync("""CREATE INDEX IF NOT EXISTS "IX_PartnerSettlements_PartnerId" ON "PartnerSettlements" ("PartnerId");""");
        await ExecIgnoreAsync("""CREATE UNIQUE INDEX IF NOT EXISTS "IX_CashShifts_OpenCenter" ON "CashShifts" ("AccountingCenterId") WHERE "IsOpen" = TRUE;""");
        await ExecIgnoreAsync("""
            DO $$ BEGIN
              IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_PriceHistories_Products_ProductId') THEN
                ALTER TABLE "PriceHistories" ADD CONSTRAINT "FK_PriceHistories_Products_ProductId"
                  FOREIGN KEY ("ProductId") REFERENCES "Products" ("Id") ON DELETE CASCADE;
              END IF;
            END $$;
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "ClosedPeriods" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "PeriodFrom" timestamp with time zone NOT NULL,
                "PeriodTo" timestamp with time zone NOT NULL,
                "ClosedAt" timestamp with time zone NOT NULL,
                "ClosedByUserId" uuid NOT NULL,
                "Comment" text NULL,
                "DocumentsCount" integer NOT NULL DEFAULT 0
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "PrintTemplates" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "Code" character varying(64) NOT NULL,
                "Name" character varying(128) NOT NULL,
                "Body" text NOT NULL,
                "IsDefault" boolean NOT NULL DEFAULT false,
                "UpdatedAt" timestamp with time zone NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "Notifications" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "Kind" character varying(32) NOT NULL,
                "Title" character varying(256) NOT NULL,
                "Body" text NOT NULL,
                "Link" character varying(256) NULL,
                "IsRead" boolean NOT NULL DEFAULT false,
                "CreatedAt" timestamp with time zone NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "InventoryOfflineBatches" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "ClientKey" character varying(64) NOT NULL,
                "WarehouseId" uuid NOT NULL,
                "DocumentId" uuid NULL,
                "LinesCount" integer NOT NULL DEFAULT 0,
                "SyncedAt" timestamp with time zone NOT NULL,
                "UserId" uuid NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "StorageLocations" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "WarehouseId" uuid NOT NULL,
                "Code" character varying(32) NOT NULL,
                "Name" character varying(128) NOT NULL,
                "Zone" character varying(64) NULL,
                "IsActive" boolean NOT NULL DEFAULT true
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "ProductLocations" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "WarehouseId" uuid NOT NULL,
                "ProductId" uuid NOT NULL,
                "StorageLocationId" uuid NOT NULL,
                "Quantity" numeric NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "SerialNumbers" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "ProductId" uuid NOT NULL,
                "WarehouseId" uuid NOT NULL,
                "Serial" character varying(128) NOT NULL,
                "Status" integer NOT NULL,
                "WarrantyUntil" timestamp with time zone NULL,
                "PartnerId" uuid NULL,
                "SaleDocumentId" uuid NULL,
                "SoldAt" timestamp with time zone NULL,
                "CreatedAt" timestamp with time zone NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "RepairTickets" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "Number" character varying(32) NOT NULL,
                "PartnerId" uuid NULL,
                "ProductId" uuid NULL,
                "SerialNumberId" uuid NULL,
                "SerialText" character varying(128) NULL,
                "Issue" text NOT NULL,
                "Diagnosis" text NULL,
                "WorkDone" text NULL,
                "Status" integer NOT NULL,
                "UnderWarranty" boolean NOT NULL DEFAULT false,
                "PartsCost" numeric NOT NULL,
                "LaborCost" numeric NOT NULL,
                "TotalCost" numeric NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "ReadyAt" timestamp with time zone NULL,
                "IssuedAt" timestamp with time zone NULL,
                "CreatedByUserId" uuid NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "RepairParts" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "RepairTicketId" uuid NOT NULL,
                "ProductId" uuid NOT NULL,
                "Quantity" numeric NOT NULL,
                "UnitCost" numeric NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "TechCards" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "ProductId" uuid NOT NULL,
                "Name" character varying(128) NOT NULL,
                "OutputQty" numeric NOT NULL,
                "IsActive" boolean NOT NULL DEFAULT true
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "TechCardLines" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "TechCardId" uuid NOT NULL,
                "MaterialProductId" uuid NOT NULL,
                "Quantity" numeric NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "ProductionOrders" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "Number" character varying(32) NOT NULL,
                "TechCardId" uuid NOT NULL,
                "WarehouseId" uuid NOT NULL,
                "PlannedQty" numeric NOT NULL,
                "ProducedQty" numeric NOT NULL,
                "MaterialCost" numeric NOT NULL,
                "Status" integer NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CompletedAt" timestamp with time zone NULL,
                "CreatedByUserId" uuid NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "PayrollRules" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "UserId" uuid NULL,
                "BaseSalary" numeric NOT NULL,
                "SalePercent" numeric NOT NULL,
                "ProfitPercent" numeric NOT NULL,
                "IsActive" boolean NOT NULL DEFAULT true
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "PayrollPeriods" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "PeriodFrom" timestamp with time zone NOT NULL,
                "PeriodTo" timestamp with time zone NOT NULL,
                "Status" character varying(32) NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "PayrollLines" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "PayrollPeriodId" uuid NOT NULL,
                "UserId" uuid NOT NULL,
                "SalesAmount" numeric NOT NULL,
                "ProfitAmount" numeric NOT NULL,
                "BaseSalary" numeric NOT NULL,
                "Bonus" numeric NOT NULL,
                "Total" numeric NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "StockLimits" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "WarehouseId" uuid NOT NULL,
                "ProductId" uuid NOT NULL,
                "MinQty" numeric NOT NULL,
                "MaxQty" numeric NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "Shipments" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "Carrier" integer NOT NULL,
                "DocumentId" uuid NULL,
                "PartnerId" uuid NULL,
                "TrackingNumber" character varying(64) NOT NULL,
                "RecipientName" character varying(128) NOT NULL,
                "RecipientPhone" character varying(64) NOT NULL,
                "City" character varying(128) NOT NULL,
                "WarehouseRef" character varying(128) NOT NULL,
                "Weight" numeric NOT NULL,
                "DeclaredValue" numeric NOT NULL,
                "Status" character varying(64) NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "MarketplaceConnections" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "Name" character varying(128) NOT NULL,
                "Kind" integer NOT NULL,
                "ApiKey" text NULL,
                "ApiSecret" text NULL,
                "ShopId" character varying(128) NULL,
                "IsActive" boolean NOT NULL DEFAULT true,
                "LastSyncAt" timestamp with time zone NULL,
                "LastSyncStatus" text NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "MarketplaceOrders" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "ConnectionId" uuid NOT NULL,
                "ExternalOrderId" character varying(128) NOT NULL,
                "CustomerName" character varying(128) NOT NULL,
                "CustomerPhone" character varying(64) NULL,
                "TotalAmount" numeric NOT NULL,
                "Status" character varying(32) NOT NULL,
                "ItemsJson" text NOT NULL,
                "LinkedDocumentId" uuid NULL,
                "ImportedAt" timestamp with time zone NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "MessageCampaigns" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "Name" character varying(128) NOT NULL,
                "Channel" integer NOT NULL,
                "Template" text NOT NULL,
                "SentCount" integer NOT NULL DEFAULT 0,
                "CreatedAt" timestamp with time zone NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "OutboundMessages" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "CampaignId" uuid NULL,
                "PartnerId" uuid NULL,
                "Channel" integer NOT NULL,
                "Recipient" character varying(128) NOT NULL,
                "Body" text NOT NULL,
                "Status" integer NOT NULL,
                "Error" text NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "SentAt" timestamp with time zone NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "BankStatements" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "Provider" integer NOT NULL,
                "ExternalId" character varying(128) NOT NULL,
                "OperationDate" timestamp with time zone NOT NULL,
                "Amount" numeric NOT NULL,
                "CounterpartName" character varying(256) NOT NULL,
                "Description" text NULL,
                "Matched" boolean NOT NULL DEFAULT false,
                "MatchedDocumentId" uuid NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "TaxInvoices" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "Number" character varying(32) NOT NULL,
                "PartnerId" uuid NULL,
                "SourceDocumentId" uuid NULL,
                "AmountWithoutVat" numeric NOT NULL,
                "VatAmount" numeric NOT NULL,
                "TotalWithVat" numeric NOT NULL,
                "VatRate" numeric NOT NULL,
                "IsFiscalStock" boolean NOT NULL DEFAULT true,
                "Status" character varying(32) NOT NULL,
                "XmlPayload" text NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL
            );
            """);
        await ExecIgnoreAsync("""
            CREATE TABLE IF NOT EXISTS "IntegrationSettings" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "NovaPoshtaApiKey" text NULL,
                "SenderCityRef" character varying(128) NULL,
                "SenderWarehouseRef" character varying(128) NULL,
                "SenderPhone" character varying(64) NULL,
                "TurbosmsToken" text NULL,
                "SmsSender" character varying(64) NULL,
                "TelegramBotToken" text NULL,
                "Privat24MerchantId" character varying(128) NULL,
                "Privat24Token" text NULL,
                "MonobankToken" text NULL,
                "UseMockIntegrations" boolean NOT NULL DEFAULT true
            );
            """);
    }

    private async Task AddColumnIfMissingSqliteAsync(string table, string column, string typeSql)
    {
        try
        {
            var conn = db.Database.GetDbConnection();
            if (conn.State != System.Data.ConnectionState.Open)
                await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"PRAGMA table_info(\"{table}\")";
            var cols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await using (var reader = await cmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                    cols.Add(reader.GetString(1));
            }
            if (cols.Contains(column)) return;
#pragma warning disable EF1002
            await db.Database.ExecuteSqlRawAsync($"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" {typeSql}");
#pragma warning restore EF1002
            log.LogInformation("SQLite added column {Table}.{Column}", table, column);
        }
        catch (Exception ex)
        {
            log.LogDebug(ex, "Add column {Table}.{Column} skipped", table, column);
        }
    }

    private async Task AddColumnIfMissingPostgresAsync(string table, string column, string typeSql)
    {
        try
        {
#pragma warning disable EF1002
            await db.Database.ExecuteSqlRawAsync($"""
                DO $$ BEGIN
                  IF NOT EXISTS (
                    SELECT 1 FROM information_schema.columns
                    WHERE table_schema = current_schema() AND table_name = '{table}' AND column_name = '{column}'
                  ) THEN
                    ALTER TABLE "{table}" ADD COLUMN "{column}" {typeSql};
                  END IF;
                END $$;
                """);
#pragma warning restore EF1002
        }
        catch (Exception ex)
        {
            log.LogDebug(ex, "PG add column {Table}.{Column} skipped", table, column);
        }
    }

    private async Task ExecIgnoreAsync(string sql)
    {
        try { await db.Database.ExecuteSqlRawAsync(sql); }
        catch (Exception ex) { log.LogDebug(ex, "SQL skip: {Sql}", sql.Split('\n')[0]); }
    }

    private async Task EnsureSchemaMetaAsync()
    {
        var meta = await db.SchemaMeta.FirstOrDefaultAsync(s => s.Key == "version");
        if (meta is null)
            db.SchemaMeta.Add(new SchemaMeta { Key = "version", Value = TargetVersion });
        else
            meta.Value = TargetVersion;
        await db.SaveChangesAsync();
    }
}
