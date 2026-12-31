using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Domain;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Data;

public static class DbSeeder
{
    public const string SchemaVersion = "24";

    public static async Task SeedAsync(AppDbContext db)
    {
        if (await db.Users.AnyAsync())
        {
            if (!await db.Roles.AnyAsync(r => r.Code == Roles.Viewer))
            {
                db.Roles.Add(new Role
                {
                    Code = Roles.Viewer,
                    Name = "Спостерігач",
                    PermissionsJson = JsonSerializer.Serialize(new[]
                    {
                        Permissions.ReportsView, Permissions.ProductsView, Permissions.WarehouseView, Permissions.DocumentsView
                    })
                });
                await db.SaveChangesAsync();
            }
            // ensure PRRO settings exist
            if (!await db.PrroSettings.AnyAsync())
            {
                db.PrroSettings.Add(new PrroSettings
                {
                    Enabled = true,
                    Provider = "Mock",
                    CashierName = "Касир",
                    PointName = "Каса 1",
                    AutoFiscalizeSales = true,
                    BonusPercent = 1
                });
                await db.SaveChangesAsync();
            }
            return;
        }

        var company = new Company
        {
            Name = "Мій магазин",
            CurrencyCode = "UAH",
            CurrencySymbol = "₴"
        };
        db.Companies.Add(company);

        var store = new AccountingCenter
        {
            CompanyId = company.Id,
            Name = "Магазин №1",
            Code = "SHOP1",
            IsWarehouse = false
        };
        var central = new AccountingCenter
        {
            CompanyId = company.Id,
            Name = "Центральний склад",
            Code = "WH-CENTRAL",
            IsWarehouse = true
        };
        var shop2 = new AccountingCenter
        {
            CompanyId = company.Id,
            Name = "Магазин №2",
            Code = "SHOP2",
            IsWarehouse = false
        };
        db.AccountingCenters.AddRange(store, central, shop2);

        var whShop1 = new Warehouse { AccountingCenterId = store.Id, Name = "Склад магазину 1", IsDefault = true };
        var whCentral = new Warehouse { AccountingCenterId = central.Id, Name = "Центральний склад", IsDefault = true };
        var whShop2 = new Warehouse { AccountingCenterId = shop2.Id, Name = "Склад магазину 2", IsDefault = true };
        db.Warehouses.AddRange(whShop1, whCentral, whShop2);

        var ownerRole = new Role
        {
            Code = Roles.Owner,
            Name = "Власник",
            PermissionsJson = JsonSerializer.Serialize(Permissions.All)
        };
        var cashierRole = new Role
        {
            Code = Roles.Cashier,
            Name = "Касир",
            PermissionsJson = JsonSerializer.Serialize(new[]
            {
                Permissions.PosUse, Permissions.ProductsView, Permissions.DocumentsView,
                Permissions.WarehouseView, Permissions.PartnersView, Permissions.FiscalUse
            })
        };
        var merchRole = new Role
        {
            Code = Roles.Merchandiser,
            Name = "Товарознавець",
            PermissionsJson = JsonSerializer.Serialize(new[]
            {
                Permissions.ProductsView, Permissions.ProductsEdit,
                Permissions.DocumentsView, Permissions.DocumentsPost,
                Permissions.WarehouseView, Permissions.PartnersView, Permissions.PartnersEdit,
                Permissions.ReportsView, Permissions.NetworkManage
            })
        };
        var viewerRole = new Role
        {
            Code = Roles.Viewer,
            Name = "Спостерігач",
            PermissionsJson = JsonSerializer.Serialize(new[]
            {
                Permissions.ReportsView, Permissions.ProductsView, Permissions.WarehouseView, Permissions.DocumentsView
            })
        };
        db.Roles.AddRange(ownerRole, cashierRole, merchRole, viewerRole);

        db.Users.Add(new User
        {
            Login = "admin",
            DisplayName = "Адміністратор",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("admin"),
            RoleId = ownerRole.Id,
            DefaultAccountingCenterId = store.Id,
            MustChangePassword = true
        });
        db.Users.Add(new User
        {
            Login = "cashier",
            DisplayName = "Касир",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("cashier"),
            RoleId = cashierRole.Id,
            DefaultAccountingCenterId = store.Id,
            MustChangePassword = true
        });

        var typeClothes = new ProductType { Name = "Одяг" };
        var typeFood = new ProductType { Name = "Продукти" };
        var typeOther = new ProductType { Name = "Інше" };
        var typeSets = new ProductType { Name = "Комплекти" };
        db.ProductTypes.AddRange(typeClothes, typeFood, typeOther, typeSets);

        var tshirt = new Product
        {
            ProductTypeId = typeClothes.Id,
            Name = "Футболка базова",
            Article = "TSH-001",
            Barcode = "4820000000001",
            PurchasePrice = 200,
            RetailPrice = 450,
            WholesalePrice = 350,
            Unit = "шт"
        };
        var coffee = new Product
        {
            ProductTypeId = typeFood.Id,
            Name = "Кава зернова 1 кг",
            Article = "COF-001",
            Barcode = "4820000000002",
            PurchasePrice = 280,
            RetailPrice = 420,
            WholesalePrice = 360,
            Unit = "шт"
        };
        var bag = new Product
        {
            ProductTypeId = typeOther.Id,
            Name = "Пакет паперовий",
            Article = "BAG-001",
            Barcode = "4820000000003",
            PurchasePrice = 2,
            RetailPrice = 5,
            Unit = "шт"
        };
        var giftBox = new Product
        {
            ProductTypeId = typeSets.Id,
            Name = "Подарунковий набір",
            Article = "SET-001",
            Barcode = "4820000000004",
            PurchasePrice = 0,
            RetailPrice = 499,
            WholesalePrice = 420,
            Unit = "шт"
        };
        // Wave 45: barcode prefix "2"+PLU so scale EAN (2+PLU+grams) resolves to this product
        var sugar = new Product
        {
            ProductTypeId = typeFood.Id,
            Name = "Цукор ваговий",
            Article = "00005",
            Barcode = "2000050000009", // prefix 200005… matches scale productKey "200005"
            PurchasePrice = 25,
            RetailPrice = 38,
            Unit = "кг",
            IsWeighted = true
        };
        db.Products.AddRange(tshirt, coffee, bag, giftBox, sugar);

        db.WholesaleTiers.AddRange(
            new WholesaleTier { ProductId = tshirt.Id, MinQuantity = 5, Price = 340 },
            new WholesaleTier { ProductId = tshirt.Id, MinQuantity = 20, Price = 320 },
            new WholesaleTier { ProductId = coffee.Id, MinQuantity = 10, Price = 340 }
        );

        // BOM: подарунковий набір = футболка + кава + пакет
        db.BomComponents.AddRange(
            new BomComponent { ProductId = giftBox.Id, ComponentProductId = tshirt.Id, Quantity = 1 },
            new BomComponent { ProductId = giftBox.Id, ComponentProductId = coffee.Id, Quantity = 1 },
            new BomComponent { ProductId = giftBox.Id, ComponentProductId = bag.Id, Quantity = 1 }
        );

        db.Partners.AddRange(
            new Partner { Name = "Роздрібний покупець", Kind = PartnerKind.Customer },
            new Partner { Name = "ТОВ Постачальник Приклад", Kind = PartnerKind.Supplier, Phone = "+380501112233" },
            new Partner
            {
                Name = "Іван Постійний",
                Kind = PartnerKind.Customer,
                DiscountCardCode = "DC0001",
                DiscountPercent = 5,
                Phone = "+380671234567",
                BonusBalance = 50
            },
            new Partner
            {
                Name = "ФОП Оптовий Клієнт",
                Kind = PartnerKind.Customer,
                UseWholesale = true,
                Phone = "+380931112233",
                DiscountCardCode = "WH001"
            }
        );

        db.PromoRules.Add(new PromoRule
        {
            Name = "−10% на одяг",
            Kind = PromoKind.PercentOff,
            Value = 10,
            ProductTypeId = typeClothes.Id,
            IsActive = true
        });

        db.GiftCertificates.Add(new GiftCertificate
        {
            Code = "GC-DEMO-1000",
            InitialAmount = 1000,
            Balance = 1000,
            Status = GiftCertStatus.Active,
            ExpiresAt = DateTime.UtcNow.AddYears(1)
        });

        db.PrroSettings.Add(new PrroSettings
        {
            Enabled = true,
            Provider = "Mock",
            CashierName = "Касир",
            PointName = "Каса 1",
            AutoFiscalizeSales = true,
            BonusPercent = 1
        });

        db.SequenceCounters.AddRange(
            new SequenceCounter { Name = "doc.receipt", Value = 0 },
            new SequenceCounter { Name = "doc.sale", Value = 0 },
            new SequenceCounter { Name = "doc.return", Value = 0 },
            new SequenceCounter { Name = "doc.writeoff", Value = 0 },
            new SequenceCounter { Name = "doc.inventory", Value = 0 },
            new SequenceCounter { Name = "doc.transfer", Value = 0 },
            new SequenceCounter { Name = "doc.invoice", Value = 0 },
            new SequenceCounter { Name = "doc.assembly", Value = 0 },
            new SequenceCounter { Name = "repair", Value = 0 },
            new SequenceCounter { Name = "prod.order", Value = 0 },
            new SequenceCounter { Name = "shipment", Value = 0 },
            new SequenceCounter { Name = "tax.invoice", Value = 0 }
        );

        // Wave 3 seed
        db.StorageLocations.AddRange(
            new StorageLocation { WarehouseId = whShop1.Id, Code = "A-01", Name = "Стелаж A" },
            new StorageLocation { WarehouseId = whShop1.Id, Code = "B-02", Name = "Стелаж B" },
            new StorageLocation { WarehouseId = whCentral.Id, Code = "WH-01", Name = "Зона приймання" }
        );

        db.SerialNumbers.Add(new SerialNumber
        {
            ProductId = coffee.Id,
            Serial = "SN-COF-DEMO-001",
            WarehouseId = whShop1.Id,
            WarrantyMonths = 12,
            Status = SerialStatus.InStock
        });

        db.TechCards.Add(new TechCard
        {
            Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
            ProductId = giftBox.Id,
            Name = "Збірка подарункового набору",
            OutputQty = 1
        });
        // lines added after save need card id - use fixed id
        db.TechCardLines.AddRange(
            new TechCardLine { TechCardId = Guid.Parse("11111111-1111-1111-1111-111111111111"), MaterialProductId = tshirt.Id, Quantity = 1 },
            new TechCardLine { TechCardId = Guid.Parse("11111111-1111-1111-1111-111111111111"), MaterialProductId = coffee.Id, Quantity = 1 },
            new TechCardLine { TechCardId = Guid.Parse("11111111-1111-1111-1111-111111111111"), MaterialProductId = bag.Id, Quantity = 1 }
        );

        db.PayrollRules.Add(new PayrollRule { BaseSalary = 8000, SalePercent = 3, ProfitPercent = 1, IsActive = true });

        db.StockLimits.Add(new StockLimit
        {
            WarehouseId = whShop1.Id,
            ProductId = bag.Id,
            MinQty = 20,
            MaxQty = 100
        });

        db.MarketplaceConnections.Add(new MarketplaceConnection
        {
            Kind = MarketplaceKind.Prom,
            Name = "Prom.ua (demo)",
            IsActive = true,
            ApiKey = "demo"
        });
        db.MarketplaceConnections.Add(new MarketplaceConnection
        {
            Kind = MarketplaceKind.Rozetka,
            Name = "Rozetka (demo)",
            IsActive = true,
            ApiKey = "demo"
        });

        db.IntegrationSettings.Add(new IntegrationSettings
        {
            UseMockIntegrations = true,
            NovaPoshtaApiKey = "",
            EmailFrom = "noreply@softfortorg.local"
        });

        var meta = await db.SchemaMeta.FirstOrDefaultAsync(s => s.Key == "version");
        if (meta is null)
            db.SchemaMeta.Add(new SchemaMeta { Key = "version", Value = SchemaVersion });
        else
            meta.Value = SchemaVersion;

        await db.SaveChangesAsync();
    }
}
