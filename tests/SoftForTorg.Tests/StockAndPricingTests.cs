using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;
using Xunit;

namespace SoftForTorg.Tests;

public class StockAndPricingTests
{
    private static IConfiguration Cfg(bool allowNegative = false) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Stock:AllowNegative"] = allowNegative ? "true" : "false"
        }).Build();

    private static AppDbContext CreateDb()
    {
        var opts = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={Path.Combine(Path.GetTempPath(), $"sft-test-{Guid.NewGuid():N}.db")}")
            .Options;
        var db = new AppDbContext(opts);
        db.Database.EnsureCreated();
        return db;
    }

    private sealed record TestSeed(Warehouse Warehouse, Guid UserId);

    private static async Task<TestSeed> SeedWarehouseAsync(AppDbContext db, string name = "W1")
    {
        var company = new Company { Name = "Test Co" };
        db.Companies.Add(company);
        var center = new AccountingCenter
        {
            CompanyId = company.Id,
            Name = "Test Center",
            Code = $"C-{Guid.NewGuid():N}"[..12]
        };
        db.AccountingCenters.Add(center);
        var wh = new Warehouse
        {
            AccountingCenterId = center.Id,
            Name = name,
            IsDefault = true
        };
        db.Warehouses.Add(wh);
        var role = new Role { Code = "owner", Name = "Owner", PermissionsJson = "[]" };
        db.Roles.Add(role);
        var user = new User
        {
            Login = $"u-{Guid.NewGuid():N}"[..12],
            DisplayName = "Tester",
            PasswordHash = "x",
            RoleId = role.Id,
            DefaultAccountingCenterId = center.Id
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return new TestSeed(wh, user.Id);
    }

    [Fact]
    public async Task Receipt_then_sale_updates_balance()
    {
        await using var db = CreateDb();
        var seed = await SeedWarehouseAsync(db);
        var wh = seed.Warehouse;
        var product = new Product { Name = "Test", PurchasePrice = 10, RetailPrice = 20, Barcode = "1" };
        db.Products.Add(product);
        await db.SaveChangesAsync();

        var stock = new StockService(db, Cfg());
        var docIn = new Document
        {
            Type = DocumentType.Receipt,
            WarehouseId = wh.Id,
            Status = DocumentStatus.Posted,
            PostedAt = DateTime.UtcNow,
            Number = "T1",
            CreatedByUserId = seed.UserId,
            Lines =
            [
                new DocumentLine { ProductId = product.Id, Quantity = 5, PurchasePrice = 10, Price = 20, LineNo = 1 }
            ]
        };
        db.Documents.Add(docIn);
        await db.SaveChangesAsync();
        await stock.ApplyDocumentAsync(docIn);
        await db.SaveChangesAsync();

        var qty = await stock.GetQuantityAsync(wh.Id, product.Id);
        Assert.Equal(5, qty);

        var docOut = new Document
        {
            Type = DocumentType.Sale,
            WarehouseId = wh.Id,
            Status = DocumentStatus.Posted,
            PostedAt = DateTime.UtcNow,
            Number = "T2",
            CreatedByUserId = seed.UserId,
            Lines =
            [
                new DocumentLine { ProductId = product.Id, Quantity = 2, Price = 20, LineNo = 1 }
            ]
        };
        db.Documents.Add(docOut);
        await db.SaveChangesAsync();
        await stock.ApplyDocumentAsync(docOut);
        await db.SaveChangesAsync();

        qty = await stock.GetQuantityAsync(wh.Id, product.Id);
        Assert.Equal(3, qty);

        await stock.ReverseDocumentAsync(docOut);
        await db.SaveChangesAsync();
        qty = await stock.GetQuantityAsync(wh.Id, product.Id);
        Assert.Equal(5, qty);
    }

    [Fact]
    public async Task Reverse_receipt_restores_zero_stock()
    {
        await using var db = CreateDb();
        var seed = await SeedWarehouseAsync(db, "W2");
        var wh = seed.Warehouse;
        var product = new Product { Name = "Milk", PurchasePrice = 20, RetailPrice = 30, Barcode = "3" };
        db.Products.Add(product);
        await db.SaveChangesAsync();

        var stock = new StockService(db, Cfg());
        var docIn = new Document
        {
            Type = DocumentType.Receipt,
            WarehouseId = wh.Id,
            Status = DocumentStatus.Posted,
            PostedAt = DateTime.UtcNow,
            Number = "R1",
            CreatedByUserId = seed.UserId,
            Lines =
            [
                new DocumentLine { ProductId = product.Id, Quantity = 10, PurchasePrice = 20, Price = 30, LineNo = 1 }
            ]
        };
        db.Documents.Add(docIn);
        await db.SaveChangesAsync();
        await stock.ApplyDocumentAsync(docIn);
        await db.SaveChangesAsync();

        Assert.Equal(10, await stock.GetQuantityAsync(wh.Id, product.Id));

        await stock.ReverseDocumentAsync(docIn);
        await db.SaveChangesAsync();
        Assert.Equal(0, await stock.GetQuantityAsync(wh.Id, product.Id));
    }

    [Fact]
    public async Task Wholesale_tier_price()
    {
        await using var db = CreateDb();
        var p = new Product
        {
            Name = "Shirt",
            RetailPrice = 450,
            WholesalePrice = 350,
            Barcode = "2"
        };
        db.Products.Add(p);
        await db.SaveChangesAsync();
        db.WholesaleTiers.AddRange(
            new WholesaleTier { ProductId = p.Id, MinQuantity = 5, Price = 340 },
            new WholesaleTier { ProductId = p.Id, MinQuantity = 20, Price = 320 });
        await db.SaveChangesAsync();

        var pricing = new PricingService(db);
        var r1 = await pricing.ResolvePriceAsync(p.Id, 1, wholesale: false);
        Assert.Equal(450, r1);
        var r5 = await pricing.ResolvePriceAsync(p.Id, 5, wholesale: true);
        Assert.Equal(340, r5);
        var r20 = await pricing.ResolvePriceAsync(p.Id, 20, wholesale: true);
        Assert.Equal(320, r20);
    }

    [Fact]
    public void Template_render_placeholders()
    {
        var text = TemplateService.Render("Hello {{name}} total {{total}}", new Dictionary<string, string>
        {
            ["name"] = "World",
            ["total"] = "100"
        });
        Assert.Equal("Hello World total 100", text);
    }

    [Fact]
    public void Ean13_check_digit_valid()
    {
        var code = SoftForTorg.Server.Services.BarcodeUtil.GenerateEan13("482");
        Assert.Equal(13, code.Length);
        Assert.True(SoftForTorg.Server.Services.BarcodeUtil.ValidateEan13(code));
    }

    [Fact]
    public void Ean13_rejects_bad_length()
    {
        Assert.False(SoftForTorg.Server.Services.BarcodeUtil.ValidateEan13("123"));
        Assert.False(SoftForTorg.Server.Services.BarcodeUtil.ValidateEan13("2000000000000")); // wrong check
    }

    [Fact]
    public async Task Sale_without_stock_throws()
    {
        await using var db = CreateDb();
        var seed = await SeedWarehouseAsync(db, "W3");
        var product = new Product { Name = "NoStock", PurchasePrice = 1, RetailPrice = 2, Barcode = "4" };
        db.Products.Add(product);
        await db.SaveChangesAsync();

        var stock = new StockService(db, Cfg(allowNegative: false));
        var sale = new Document
        {
            Type = DocumentType.Sale,
            WarehouseId = seed.Warehouse.Id,
            Status = DocumentStatus.Posted,
            PostedAt = DateTime.UtcNow,
            Number = "S0",
            CreatedByUserId = seed.UserId,
            Lines =
            [
                new DocumentLine { ProductId = product.Id, Quantity = 1, Price = 2, LineNo = 1 }
            ]
        };
        db.Documents.Add(sale);
        await db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => stock.ApplyDocumentAsync(sale));
        Assert.Contains("NoStock", ex.Message);
    }

    [Fact]
    public async Task Live_fiscal_fail_blocks_sale_when_configured()
    {
        await using var db = CreateDb();
        db.PrroSettings.Add(new PrroSettings
        {
            Enabled = true,
            Provider = "Mock",
            LiveMode = true,
            BlockSaleOnFiscalFail = true,
            AutoFiscalizeSales = true,
        });
        await db.SaveChangesAsync();

        var secrets = new SecretProtector(
            new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection().Build(),
            new JwtOptions { Key = "unit-test-secret-key-at-least-32-chars!!" });
        var prro = new PrroService(
            db,
            new IPrroProvider[] { new MockPrroProvider() },
            Microsoft.Extensions.Logging.Abstractions.NullLogger<PrroService>.Instance,
            secrets);

        var fr = new FiscalReceipt
        {
            Status = FiscalStatus.Failed,
            Error = "Checkbox: test fail",
        };
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            prro.EnsureFiscalOkOrThrowAsync(fr, isReturn: false));
        Assert.Contains("скасовано", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Fiscal_fail_allowed_when_not_live()
    {
        await using var db = CreateDb();
        db.PrroSettings.Add(new PrroSettings
        {
            Enabled = true,
            Provider = "Mock",
            LiveMode = false,
            BlockSaleOnFiscalFail = true,
            AutoFiscalizeSales = true,
        });
        await db.SaveChangesAsync();

        var secrets = new SecretProtector(
            new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection().Build(),
            new JwtOptions { Key = "unit-test-secret-key-at-least-32-chars!!" });
        var prro = new PrroService(
            db,
            new IPrroProvider[] { new MockPrroProvider() },
            Microsoft.Extensions.Logging.Abstractions.NullLogger<PrroService>.Instance,
            secrets);

        var fr = new FiscalReceipt { Status = FiscalStatus.Failed, Error = "x" };
        await prro.EnsureFiscalOkOrThrowAsync(fr); // must not throw
    }

    [Fact]
    public async Task Avg_cost_weighted_on_receipt()
    {
        await using var db = CreateDb();
        var seed = await SeedWarehouseAsync(db, "W4");
        var product = new Product { Name = "Avg", PurchasePrice = 10, RetailPrice = 20, Barcode = "5" };
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var stock = new StockService(db, Cfg());

        var r1 = new Document
        {
            Type = DocumentType.Receipt, WarehouseId = seed.Warehouse.Id, Status = DocumentStatus.Posted,
            PostedAt = DateTime.UtcNow, Number = "A1", CreatedByUserId = seed.UserId,
            Lines = [new DocumentLine { ProductId = product.Id, Quantity = 2, PurchasePrice = 10, Price = 20, LineNo = 1 }]
        };
        db.Documents.Add(r1);
        await db.SaveChangesAsync();
        await stock.ApplyDocumentAsync(r1);
        await db.SaveChangesAsync();

        var r2 = new Document
        {
            Type = DocumentType.Receipt, WarehouseId = seed.Warehouse.Id, Status = DocumentStatus.Posted,
            PostedAt = DateTime.UtcNow, Number = "A2", CreatedByUserId = seed.UserId,
            Lines = [new DocumentLine { ProductId = product.Id, Quantity = 2, PurchasePrice = 20, Price = 30, LineNo = 1 }]
        };
        db.Documents.Add(r2);
        await db.SaveChangesAsync();
        await stock.ApplyDocumentAsync(r2);
        await db.SaveChangesAsync();

        var avg = await stock.GetAvgCostAsync(seed.Warehouse.Id, product.Id);
        Assert.Equal(15m, avg); // (2*10 + 2*20) / 4
    }

    [Fact]
    public async Task Price_history_tracks_change()
    {
        await using var db = CreateDb();
        var p = new Product { Name = "X", PurchasePrice = 10, RetailPrice = 20, Barcode = "9" };
        db.Products.Add(p);
        await db.SaveChangesAsync();

        var svc = new PriceHistoryService(db);
        var oldP = p.PurchasePrice;
        var oldR = p.RetailPrice;
        p.RetailPrice = 25;
        svc.Track(p, oldP, oldR, null, "manual", null);
        await db.SaveChangesAsync();

        var hist = await svc.ListAsync(p.Id);
        Assert.Single(hist);
    }

    [Fact]
    public async Task Inventory_adjusts_to_fact_and_stores_book_qty()
    {
        await using var db = CreateDb();
        var seed = await SeedWarehouseAsync(db, "W5");
        var product = new Product { Name = "Inv", PurchasePrice = 10, RetailPrice = 20, Barcode = "17" };
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var stock = new StockService(db, Cfg());

        var receipt = new Document
        {
            Type = DocumentType.Receipt, WarehouseId = seed.Warehouse.Id, Status = DocumentStatus.Posted,
            PostedAt = DateTime.UtcNow, Number = "IR1", CreatedByUserId = seed.UserId,
            Lines = [new DocumentLine { ProductId = product.Id, Quantity = 10, PurchasePrice = 10, Price = 20, LineNo = 1 }]
        };
        db.Documents.Add(receipt);
        await db.SaveChangesAsync();
        await stock.ApplyDocumentAsync(receipt);
        await db.SaveChangesAsync();

        var inv = new Document
        {
            Type = DocumentType.Inventory, WarehouseId = seed.Warehouse.Id, Status = DocumentStatus.Posted,
            PostedAt = DateTime.UtcNow, Number = "INV1", CreatedByUserId = seed.UserId,
            Lines =
            [
                new DocumentLine
                {
                    ProductId = product.Id, Quantity = 7, BookQuantity = 10, PurchasePrice = 10, Price = 10, LineNo = 1
                }
            ]
        };
        db.Documents.Add(inv);
        await db.SaveChangesAsync();
        await stock.ApplyDocumentAsync(inv);
        await db.SaveChangesAsync();

        Assert.Equal(7, await stock.GetQuantityAsync(seed.Warehouse.Id, product.Id));
        var line = await db.DocumentLines.AsNoTracking().FirstAsync(l => l.DocumentId == inv.Id);
        Assert.Equal(10, line.BookQuantity);
        Assert.Equal(7, line.Quantity);
    }
}
