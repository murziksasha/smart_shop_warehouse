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
    public const string TargetVersion = "23";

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
            await db.Database.ExecuteSqlRawAsync($"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" {typeSql}");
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
            await db.Database.ExecuteSqlRawAsync($"""
                DO $$ BEGIN
                  IF NOT EXISTS (
                    SELECT 1 FROM information_schema.columns
                    WHERE table_name = '{table}' AND column_name = '{column}'
                  ) THEN
                    ALTER TABLE "{table}" ADD COLUMN "{column}" {typeSql};
                  END IF;
                END $$;
                """);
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
