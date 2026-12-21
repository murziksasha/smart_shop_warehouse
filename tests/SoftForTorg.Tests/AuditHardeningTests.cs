using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Controllers;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Server.Hubs;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;
using Xunit;

namespace SoftForTorg.Tests;

public class AuditHardeningTests
{
    private sealed class NoopRealtime : IRealtimeNotifier
    {
        public Task NotifyStockChangedAsync(Guid warehouseId, string message, Guid? targetWarehouseId = null,
            string? documentNumber = null, int? documentType = null, string? action = null) => Task.CompletedTask;
        public Task NotifyDocumentAsync(string action, Guid documentId, string number, int status) => Task.CompletedTask;
        public Task NotifyProductChangedAsync(Guid productId, string action) => Task.CompletedTask;
        public Task NotifyToastAsync(string title, string body, string? link = null) => Task.CompletedTask;
    }

    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    private static IConfiguration Cfg(bool allowNegative = false) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Stock:AllowNegative"] = allowNegative ? "true" : "false"
        }).Build();

    private static AppDbContext CreateDb()
    {
        var opts = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={Path.Combine(Path.GetTempPath(), $"sft-audit-{Guid.NewGuid():N}.db")}")
            .Options;
        var db = new AppDbContext(opts);
        db.Database.EnsureCreated();
        return db;
    }

    private static DocumentService CreateDocService(AppDbContext db, IConfiguration? cfg = null, IPrroProvider[]? providers = null)
    {
        var c = cfg ?? Cfg();
        var secrets = new SecretProtector(c, new JwtOptions { Key = "unit-test-secret-key-at-least-32-chars!!" });
        var audit = new AuditService(db);
        var periods = new PeriodService(db, audit);
        var stock = new StockService(db, c);
        var seq = new SequenceService(db);
        var marketing = new MarketingService(db);
        var prro = new PrroService(db, providers ?? [new MockPrroProvider()], NullLogger<PrroService>.Instance, secrets);
        var serials = new SaleSerialService(db, new SerialService(db));
        return new DocumentService(db, seq, stock, audit, marketing, prro, periods, serials, new NoopRealtime());
    }

    private static async Task<(Warehouse Wh, AccountingCenter Center, Guid UserId, CashShift Shift)> SeedBasicAsync(AppDbContext db)
    {
        var company = new Company { Name = "Audit Shop" };
        db.Companies.Add(company);
        var center = new AccountingCenter { CompanyId = company.Id, Name = "Main", Code = $"C-{Guid.NewGuid():N}"[..10] };
        db.AccountingCenters.Add(center);
        var wh = new Warehouse { AccountingCenterId = center.Id, Name = "Main Wh", IsDefault = true };
        db.Warehouses.Add(wh);
        var role = new Role { Code = "owner", Name = "Owner", PermissionsJson = "[]" };
        db.Roles.Add(role);
        var user = new User { Login = $"u-{Guid.NewGuid():N}"[..12], DisplayName = "User", PasswordHash = "x", RoleId = role.Id };
        db.Users.Add(user);
        var shift = new CashShift { AccountingCenterId = center.Id, OpenedByUserId = user.Id, OpeningCash = 100m, IsOpen = true };
        db.CashShifts.Add(shift);
        await db.SaveChangesAsync();
        return (wh, center, user.Id, shift);
    }

    [Fact]
    public void Controllers_HaveNoDuplicateRoutes_AndSensitiveActionsRequirePermission()
    {
        var asm = typeof(DocumentsController).Assembly;
        var controllers = asm.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .ToList();

        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var ctrl in controllers)
        {
            var ctrlRoute = ctrl.GetCustomAttribute<RouteAttribute>()?.Template ?? "";
            foreach (var m in ctrl.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                var httpAttrs = m.GetCustomAttributes<HttpMethodAttribute>().ToList();
                if (httpAttrs.Count == 0) continue;
                foreach (var attr in httpAttrs)
                {
                    var tpl = (attr.Template ?? "").Trim('/');
                    var full = string.IsNullOrEmpty(tpl) ? ctrlRoute.Trim('/') : $"{ctrlRoute.Trim('/')}/{tpl}";
                    full = full.Replace("[controller]", ctrl.Name.Replace("Controller", ""), StringComparison.OrdinalIgnoreCase);
                    // normalize route constraint names for collision detection
                    full = System.Text.RegularExpressions.Regex.Replace(full, @"\{[^}:]+:[^}]+\}", "{param}");
                    full = System.Text.RegularExpressions.Regex.Replace(full, @"\{[^}]+\}", "{param}");
                    foreach (var verb in attr.HttpMethods)
                    {
                        var key = $"{verb} {full}";
                        Assert.False(seen.TryGetValue(key, out var prev), $"Duplicate route {key}: {prev} vs {ctrl.Name}.{m.Name}");
                        seen[key] = $"{ctrl.Name}.{m.Name}";
                    }
                }
            }
        }

        // Verify previously under-protected actions now enforce RequirePermission
        Assert.NotNull(typeof(Wave4Controller).GetMethod(nameof(Wave4Controller.CompanySave))!.GetCustomAttribute<RequirePermissionAttribute>());
        Assert.NotNull(typeof(Wave4Controller).GetMethod(nameof(Wave4Controller.Suppliers))!.GetCustomAttribute<RequirePermissionAttribute>());
        Assert.NotNull(typeof(Wave4Controller).GetMethod(nameof(Wave4Controller.InvValue))!.GetCustomAttribute<RequirePermissionAttribute>());
        Assert.NotNull(typeof(ProductsController).GetMethod(nameof(ProductsController.UpdateType))!.GetCustomAttribute<RequirePermissionAttribute>());
        Assert.NotNull(typeof(ProductsController).GetMethod(nameof(ProductsController.DeleteType))!.GetCustomAttribute<RequirePermissionAttribute>());
        Assert.NotNull(typeof(ProductsController).GetMethod(nameof(ProductsController.SetBom))!.GetCustomAttribute<RequirePermissionAttribute>());
        Assert.NotNull(typeof(Wave17Controller).GetMethod(nameof(Wave17Controller.MpStatus))!.GetCustomAttribute<RequirePermissionAttribute>());
        Assert.NotNull(typeof(Wave6Controller).GetMethod(nameof(Wave6Controller.RealtimePing))!.GetCustomAttribute<RequirePermissionAttribute>());
    }

    [Fact]
    public async Task CreateReturnFromSale_PreventsDoubleReturn_AndProRatesPartialPayment()
    {
        await using var db = CreateDb();
        var (wh, _, userId, shift) = await SeedBasicAsync(db);
        var prod = new Product { Name = "Tea", PurchasePrice = 50, RetailPrice = 100, Barcode = "4820000000017" };
        db.Products.Add(prod);
        db.StockBalances.Add(new StockBalance { WarehouseId = wh.Id, ProductId = prod.Id, Quantity = 10, AvgPurchasePrice = 50 });
        await db.SaveChangesAsync();

        var docs = CreateDocService(db);
        // Customer buys 5 x 100 = 500, tenders 1000 cash (500 change)
        var sale = await docs.CreateAsync(new CreateDocumentRequest(
            DocumentType.Sale, wh.Id, null, shift.Id, null, null, null,
            [new DocumentLineInput(prod.Id, 5, 100)],
            PaidCash: 1000m,
            PostImmediately: true), userId);

        // Partial return of 2 units = 200 UAH (must NOT copy PaidCash=1000!)
        var ret1 = await docs.CreateReturnFromSaleAsync(sale.Id, userId, shift.Id,
            [new DocumentLineInput(prod.Id, 2, 100)]);
        Assert.Equal(200m, ret1.TotalAmount);
        Assert.Equal(200m, ret1.PaidCash);

        // Exceeding remaining (4 > 3 remaining) must throw
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            docs.CreateReturnFromSaleAsync(sale.Id, userId, shift.Id,
                [new DocumentLineInput(prod.Id, 4, 100)]));

        // Full remaining return (3) succeeds; then another return fails
        var ret2 = await docs.CreateReturnFromSaleAsync(sale.Id, userId, shift.Id);
        Assert.Equal(300m, ret2.TotalAmount);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            docs.CreateReturnFromSaleAsync(sale.Id, userId, shift.Id));

        // Shift report reports net cash sales (500, not 1000 tendered)
        var report = await new ReportService(db).ShiftReportAsync(shift.Id);
        Assert.Equal(500m, report.SalesCash);
        Assert.Equal(500m, report.ReturnsTotal);
        Assert.Equal(0m, report.Revenue);
    }

    [Fact]
    public async Task Prro_DecryptCopy_PreservesBlockSaleOnFiscalFail_AndCheckboxPayloadBalancesWithDiscountsAndBonuses()
    {
        await using var db = CreateDb();
        var (wh, _, userId, shift) = await SeedBasicAsync(db);
        var prod = new Product { Name = "Coffee", PurchasePrice = 40, RetailPrice = 100, Barcode = "4820000000024" };
        var partner = new Partner { Name = "Client", Kind = PartnerKind.Customer, BonusBalance = 20m };
        db.Products.Add(prod);
        db.Partners.Add(partner);
        db.StockBalances.Add(new StockBalance { WarehouseId = wh.Id, ProductId = prod.Id, Quantity = 5, AvgPurchasePrice = 40 });
        await db.SaveChangesAsync();

        var secrets = new SecretProtector(Cfg(), new JwtOptions { Key = "unit-test-secret-key-at-least-32-chars!!" });
        var cbx = new CheckboxPrroProvider(new StubHttpClientFactory(), new CheckboxSessionService(new StubHttpClientFactory(), NullLogger<CheckboxSessionService>.Instance), NullLogger<CheckboxPrroProvider>.Instance);
        var prro = new PrroService(db, [cbx], NullLogger<PrroService>.Instance, secrets);

        await prro.SaveSettingsAsync(new PrroSettings
        {
            Enabled = true,
            Provider = "Checkbox",
            LicenseKey = "test-license",
            LiveMode = false,
            BlockSaleOnFiscalFail = false,
            AutoFiscalizeSales = true
        });
        var loaded = await prro.GetSettingsAsync();
        Assert.False(loaded.BlockSaleOnFiscalFail);

        // Sale: 2 x 100 with 10% discount = 180; paid 20 bonus + 200 cash tendered (40 change -> net cash 160)
        var doc = new Document
        {
            Type = DocumentType.Sale,
            WarehouseId = wh.Id,
            PartnerId = partner.Id,
            CashShiftId = shift.Id,
            Number = "РЛ-TEST1",
            TotalAmount = 180m,
            PaidBonus = 20m,
            PaidCash = 200m,
            Lines = [new DocumentLine { ProductId = prod.Id, Product = prod, Quantity = 2, Price = 100m, DiscountPercent = 10m, Amount = 180m, LineNo = 1 }]
        };
        var res = await cbx.FiscalizeSaleAsync(doc, loaded);
        Assert.True(res.Ok);
        using var json = JsonDocument.Parse(res.Raw!);
        var root = json.RootElement;
        var goodDiscount = root.GetProperty("goods")[0].GetProperty("discounts")[0].GetProperty("value").GetInt32();
        var receiptDiscount = root.GetProperty("discounts")[0].GetProperty("value").GetInt32();
        var cashPay = root.GetProperty("payments")[0].GetProperty("value").GetInt32();
        Assert.Equal(2000, goodDiscount);     // 20.00 UAH line discount
        Assert.Equal(2000, receiptDiscount);  // 20.00 UAH bonus
        Assert.Equal(16000, cashPay);         // 160.00 UAH net cash (not 200.00 tendered)
    }

    [Fact]
    public async Task DocumentService_ValidatesPricesPaymentsShiftsAndPeriodDate()
    {
        await using var db = CreateDb();
        var (wh, _, userId, shift) = await SeedBasicAsync(db);
        var prod = new Product { Name = "Item", PurchasePrice = 10, RetailPrice = 50 };
        db.Products.Add(prod);
        db.StockBalances.Add(new StockBalance { WarehouseId = wh.Id, ProductId = prod.Id, Quantity = 10, AvgPurchasePrice = 10 });
        await db.SaveChangesAsync();

        var docs = CreateDocService(db);

        // Negative price rejected
        await Assert.ThrowsAsync<InvalidOperationException>(() => docs.CreateAsync(
            new CreateDocumentRequest(DocumentType.Sale, wh.Id, null, shift.Id, null, null, null,
                [new DocumentLineInput(prod.Id, 1, -5)], PaidCash: 0), userId));

        // Out-of-range discount rejected
        await Assert.ThrowsAsync<InvalidOperationException>(() => docs.CreateAsync(
            new CreateDocumentRequest(DocumentType.Sale, wh.Id, null, shift.Id, null, null, null,
                [new DocumentLineInput(prod.Id, 1, 50, 0, 150)], PaidCash: 0), userId));

        // Underpaid Sale rejected on post
        await Assert.ThrowsAsync<InvalidOperationException>(() => docs.CreateAsync(
            new CreateDocumentRequest(DocumentType.Sale, wh.Id, null, shift.Id, null, null, null,
                [new DocumentLineInput(prod.Id, 1, 50)], PaidCash: 10, PostImmediately: true), userId));

        // Draft dated in a closed period cannot be posted later
        var draft = await docs.CreateAsync(new CreateDocumentRequest(
            DocumentType.Receipt, wh.Id, null, null, null, null, null,
            [new DocumentLineInput(prod.Id, 2, 10)]), userId);
        var docRow = await db.Documents.FindAsync(draft.Id);
        docRow!.DocumentDate = DateTime.UtcNow.AddDays(-5);
        await db.SaveChangesAsync();

        var periods = new PeriodService(db, new AuditService(db));
        await periods.CloseAsync(DateTime.UtcNow.AddDays(-2), userId, "close old");

        await Assert.ThrowsAsync<InvalidOperationException>(() => docs.PostAsync(draft.Id, userId));
    }

    [Fact]
    public async Task CancelAsync_ReversesBonusesGiftCertSerialsAndInvoiceShipment()
    {
        await using var db = CreateDb();
        var (wh, _, userId, shift) = await SeedBasicAsync(db);
        var partner = new Partner { Name = "VIP", Kind = PartnerKind.Customer, BonusBalance = 50m };
        var prod = new Product { Name = "Phone", PurchasePrice = 500, RetailPrice = 1000, RequiresSerial = true };
        var cert = new GiftCertificate { Code = "GC-TEST-1", InitialAmount = 100, Balance = 100, Status = GiftCertStatus.Active };
        db.Partners.Add(partner);
        db.Products.Add(prod);
        db.GiftCertificates.Add(cert);
        db.StockBalances.Add(new StockBalance { WarehouseId = wh.Id, ProductId = prod.Id, Quantity = 5, AvgPurchasePrice = 500 });
        db.SerialNumbers.Add(new SerialNumber { ProductId = prod.Id, WarehouseId = wh.Id, Serial = "SN-001", Status = SerialStatus.InStock });
        await db.SaveChangesAsync();

        var docs = CreateDocService(db);
        var sale = await docs.CreateAsync(new CreateDocumentRequest(
            DocumentType.Sale, wh.Id, partner.Id, shift.Id, null, null, null,
            [new DocumentLineInput(prod.Id, 1, 1000, Serials: ["SN-001"])],
            PaidCash: 870m,
            PaidBonus: 30m,
            PaidGiftCert: 100m,
            GiftCertCode: "GC-TEST-1",
            PostImmediately: true,
            SkipFiscal: true), userId);

        // After sale: partner bonus 50 - 30 + 10 (1% of 1000) = 30; cert = 0 Redeemed; serial Sold
        var pAfter = await db.Partners.AsNoTracking().FirstAsync(p => p.Id == partner.Id);
        var cAfter = await db.GiftCertificates.AsNoTracking().FirstAsync(c => c.Id == cert.Id);
        var sAfter = await db.SerialNumbers.AsNoTracking().FirstAsync(s => s.Serial == "SN-001");
        Assert.Equal(30m, pAfter.BonusBalance);
        Assert.Equal(0m, cAfter.Balance);
        Assert.Equal(GiftCertStatus.Redeemed, cAfter.Status);
        Assert.Equal(SerialStatus.Sold, sAfter.Status);

        await docs.CancelAsync(sale.Id, userId, "mistake");

        var pCancel = await db.Partners.AsNoTracking().FirstAsync(p => p.Id == partner.Id);
        var cCancel = await db.GiftCertificates.AsNoTracking().FirstAsync(c => c.Id == cert.Id);
        var sCancel = await db.SerialNumbers.AsNoTracking().FirstAsync(s => s.Serial == "SN-001");
        Assert.Equal(50m, pCancel.BonusBalance);
        Assert.Equal(100m, cCancel.Balance);
        Assert.Equal(GiftCertStatus.Active, cCancel.Status);
        Assert.Equal(SerialStatus.InStock, sCancel.Status);
    }

    [Fact]
    public async Task StockService_RespectsReservedQuantity_AndSkipsServices()
    {
        await using var db = CreateDb();
        var (wh, _, userId, shift) = await SeedBasicAsync(db);
        var phys = new Product { Name = "Widget", PurchasePrice = 10, RetailPrice = 20 };
        var svc = new Product { Name = "Delivery", PurchasePrice = 0, RetailPrice = 50, IsService = true };
        db.Products.AddRange(phys, svc);
        db.StockBalances.Add(new StockBalance { WarehouseId = wh.Id, ProductId = phys.Id, Quantity = 3, ReservedQuantity = 2, AvgPurchasePrice = 10 });
        await db.SaveChangesAsync();

        var docs = CreateDocService(db);
        // Only 1 unit is available (3 - 2 reserved): selling 2 must fail!
        await Assert.ThrowsAsync<InvalidOperationException>(() => docs.CreateAsync(
            new CreateDocumentRequest(DocumentType.Sale, wh.Id, null, shift.Id, null, null, null,
                [new DocumentLineInput(phys.Id, 2, 20)], PaidCash: 40, PostImmediately: true), userId));

        // Selling 1 physical + 5 service units succeeds, and service creates no stock balance
        var okSale = await docs.CreateAsync(new CreateDocumentRequest(
            DocumentType.Sale, wh.Id, null, shift.Id, null, null, null,
            [new DocumentLineInput(phys.Id, 1, 20), new DocumentLineInput(svc.Id, 5, 50)],
            PaidCash: 270, PostImmediately: true), userId);
        Assert.Equal(DocumentStatus.Posted, okSale.Status);
        Assert.Null(await db.StockBalances.FirstOrDefaultAsync(b => b.ProductId == svc.Id));
    }

    [Fact]
    public async Task SchemaUpgrade_And_DbSeeder_MatchVersions_AndEnforceSingleOpenShift()
    {
        Assert.Equal(SchemaUpgradeService.TargetVersion, DbSeeder.SchemaVersion);

        await using var db = CreateDb();
        var cfg = Cfg();
        var sp = new TestServiceProvider();
        var upgrader = new SchemaUpgradeService(db, cfg, NullLogger<SchemaUpgradeService>.Instance, sp);
        await upgrader.UpgradeAsync();
        await DbSeeder.SeedAsync(db);

        Assert.NotNull(await db.Roles.FirstOrDefaultAsync(r => r.Code == Roles.Viewer));

        var center = await db.AccountingCenters.FirstAsync();
        var user = await db.Users.FirstAsync();
        var shifts = new CashShiftService(db, new AuditService(db), new PeriodService(db, new AuditService(db)));
        await shifts.OpenAsync(center.Id, user.Id, 100);
        await Assert.ThrowsAsync<InvalidOperationException>(() => shifts.OpenAsync(center.Id, user.Id, 200));
    }

    [Fact]
    public void CsvUtil_NeutralizesSpreadsheetFormulas()
    {
        Assert.Equal("'=1+1", CsvUtil.Escape("=1+1"));
        Assert.StartsWith("'", CsvUtil.Escape("=SUM(A1)"));
        Assert.StartsWith("'", CsvUtil.Escape("+123"));
        Assert.StartsWith("'", CsvUtil.Escape("-123"));
        Assert.StartsWith("'", CsvUtil.Escape("@cmd"));
        Assert.Equal("normal", CsvUtil.Escape("normal"));
    }

    private sealed class TestServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }
}
