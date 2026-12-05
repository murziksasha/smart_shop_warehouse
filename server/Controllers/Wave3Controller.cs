using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

[ApiController]
[Authorize]
[Route("api")]
public class Wave3Controller(
    LocationService locations,
    SerialService serials,
    RepairService repairs,
    ProductionService production,
    PayrollService payroll,
    StockLimitService limits,
    ShippingService shipping,
    MarketplaceService market,
    MessagingService messaging,
    BankService bank,
    TaxService tax,
    SequenceService sequences,
    AppDbContext db) : ControllerBase
{
    private Guid UserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }

    // —— Locations ——
    [HttpGet("locations")]
    [RequirePermission(Permissions.WarehouseView)]
    public async Task<ActionResult> LocList([FromQuery] Guid? warehouseId) => Ok(await locations.ListAsync(warehouseId));

    [HttpPost("locations")]
    [RequirePermission(Permissions.WarehouseView, Permissions.DocumentsPost)]
    public async Task<ActionResult> LocCreate([FromBody] LocIn input) =>
        Ok(await locations.CreateAsync(input.WarehouseId, input.Code, input.Name));

    [HttpPost("locations/assign")]
    [RequirePermission(Permissions.WarehouseView, Permissions.DocumentsPost)]
    public async Task<ActionResult> LocAssign([FromBody] LocAssignIn input)
    {
        await locations.AssignAsync(input.WarehouseId, input.ProductId, input.StorageLocationId, input.Quantity);
        return Ok(new { ok = true });
    }

    [HttpGet("locations/map")]
    [RequirePermission(Permissions.WarehouseView)]
    public async Task<ActionResult> LocMap([FromQuery] Guid warehouseId) => Ok(await locations.MapAsync(warehouseId));

    public record LocIn(Guid WarehouseId, string Code, string? Name);
    public record LocAssignIn(Guid WarehouseId, Guid ProductId, Guid StorageLocationId, decimal Quantity);

    // —— Serials ——
    [HttpGet("serials")]
    [RequirePermission(Permissions.ProductsView, Permissions.ProductsEdit)]
    public async Task<ActionResult> SerialList([FromQuery] Guid? productId, [FromQuery] SerialStatus? status) =>
        Ok(await serials.ListAsync(productId, status));

    [HttpGet("serials/{serial}")]
    [RequirePermission(Permissions.ProductsView, Permissions.PosUse)]
    public async Task<ActionResult> SerialGet(string serial)
    {
        var s = await serials.FindAsync(serial);
        return s is null ? NotFound(new { message = "S/N не знайдено" }) : Ok(s);
    }

    [HttpPost("serials")]
    [RequirePermission(Permissions.ProductsEdit)]
    public async Task<ActionResult> SerialReg([FromBody] SerialIn input)
    {
        try { return Ok(await serials.RegisterAsync(input.ProductId, input.Serial, input.WarehouseId, input.WarrantyMonths)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("serials/{serial}/sell")]
    [RequirePermission(Permissions.PosUse, Permissions.ProductsEdit)]
    public async Task<ActionResult> SerialSell(string serial, [FromBody] SerialSellIn input)
    {
        try
        {
            await serials.MarkSoldAsync(serial, input.SaleDocumentId, input.PartnerId);
            return Ok(new { ok = true });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    public record SerialIn(Guid ProductId, string Serial, Guid? WarehouseId, int WarrantyMonths = 12);
    public record SerialSellIn(Guid SaleDocumentId, Guid? PartnerId);

    // —— Repairs ——
    [HttpGet("repairs")]
    [RequirePermission(Permissions.ServiceManage)]
    public async Task<ActionResult> RepairList() => Ok(await repairs.ListAsync());

    [HttpPost("repairs")]
    [RequirePermission(Permissions.ServiceManage)]
    public async Task<ActionResult> RepairCreate([FromBody] RepairIn input)
    {
        var t = new RepairTicket
        {
            PartnerId = input.PartnerId,
            ProductId = input.ProductId,
            SerialNumberId = input.SerialNumberId,
            DeviceDescription = input.DeviceDescription,
            Defect = input.Defect,
            WarehouseId = input.WarehouseId,
            LaborCost = input.LaborCost
        };
        return Ok(await repairs.CreateAsync(t, UserId()));
    }

    [HttpPost("repairs/{id:guid}/status")]
    [RequirePermission(Permissions.ServiceManage)]
    public async Task<ActionResult> RepairStatus(Guid id, [FromBody] RepairStatusIn input)
    {
        try { return Ok(await repairs.UpdateStatusAsync(id, input.Status, input.Diagnosis, input.WorkDone, input.LaborCost)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("repairs/{id:guid}/parts")]
    [RequirePermission(Permissions.ServiceManage)]
    public async Task<ActionResult> RepairPart(Guid id, [FromBody] RepairPartIn input)
    {
        try
        {
            await repairs.AddPartAsync(id, input.ProductId, input.Quantity, input.WarehouseId);
            return Ok(new { ok = true });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    public record RepairIn(Guid? PartnerId, Guid? ProductId, Guid? SerialNumberId, string DeviceDescription, string? Defect, Guid? WarehouseId, decimal LaborCost = 0);
    public record RepairStatusIn(RepairStatus Status, string? Diagnosis, string? WorkDone, decimal LaborCost = 0);
    public record RepairPartIn(Guid ProductId, decimal Quantity, Guid WarehouseId);

    // —— Production ——
    [HttpGet("production/tech-cards")]
    [RequirePermission(Permissions.ProductionManage)]
    public async Task<ActionResult> TechCards() => Ok(await production.ListCardsAsync());

    [HttpPost("production/tech-cards")]
    [RequirePermission(Permissions.ProductionManage)]
    public async Task<ActionResult> SaveTech([FromBody] TechCardIn input)
    {
        var card = new TechCard
        {
            Id = input.Id ?? Guid.Empty,
            ProductId = input.ProductId,
            Name = input.Name,
            OutputQty = input.OutputQty,
            Notes = input.Notes,
            IsActive = true
        };
        return Ok(await production.SaveTechCardAsync(card, input.Lines.Select(l => (l.MaterialProductId, l.Quantity)).ToList()));
    }

    [HttpGet("production/orders")]
    [RequirePermission(Permissions.ProductionManage)]
    public async Task<ActionResult> ProdOrders() => Ok(await production.ListOrdersAsync());

    [HttpPost("production/orders")]
    [RequirePermission(Permissions.ProductionManage)]
    public async Task<ActionResult> ProdCreate([FromBody] ProdOrderIn input)
    {
        try { return Ok(await production.CreateOrderAsync(input.TechCardId, input.WarehouseId, input.PlannedQty, UserId())); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("production/orders/{id:guid}/produce")]
    [RequirePermission(Permissions.ProductionManage)]
    public async Task<ActionResult> Produce(Guid id, [FromBody] ProduceIn input)
    {
        try { return Ok(await production.ProduceAsync(id, input.Quantity)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    public record TechCardIn(Guid? Id, Guid ProductId, string Name, decimal OutputQty, string? Notes, List<TechLineIn> Lines);
    public record TechLineIn(Guid MaterialProductId, decimal Quantity);
    public record ProdOrderIn(Guid TechCardId, Guid WarehouseId, decimal PlannedQty);
    public record ProduceIn(decimal Quantity);

    // —— Payroll ——
    [HttpGet("payroll/periods")]
    [RequirePermission(Permissions.PayrollManage)]
    public async Task<ActionResult> PayPeriods() => Ok(await payroll.ListAsync());

    [HttpPost("payroll/calculate")]
    [RequirePermission(Permissions.PayrollManage)]
    public async Task<ActionResult> PayCalc([FromBody] PayCalcIn input) =>
        Ok(await payroll.CalculateAsync(input.From, input.To));

    [HttpPost("payroll/rules")]
    [RequirePermission(Permissions.PayrollManage)]
    public async Task<ActionResult> PayRule([FromBody] PayrollRule rule) => Ok(await payroll.SaveRuleAsync(rule));

    [HttpGet("payroll/rules")]
    [RequirePermission(Permissions.PayrollManage)]
    public async Task<ActionResult> PayRules() => Ok(await db.PayrollRules.ToListAsync());

    public record PayCalcIn(DateTime From, DateTime To);

    // —— Stock limits ——
    [HttpGet("stock-limits")]
    [RequirePermission(Permissions.WarehouseView)]
    public async Task<ActionResult> Limits([FromQuery] Guid? warehouseId)
    {
        var q = db.StockLimits.Include(l => l.Product).AsQueryable();
        if (warehouseId.HasValue) q = q.Where(l => l.WarehouseId == warehouseId);
        return Ok(await q.OrderBy(l => l.Product!.Name).ToListAsync());
    }

    [HttpPost("stock-limits")]
    [RequirePermission(Permissions.WarehouseView, Permissions.DocumentsPost)]
    public async Task<ActionResult> LimitUpsert([FromBody] StockLimit limit) => Ok(await limits.UpsertAsync(limit));

    public record StockLimitPatch(Guid WarehouseId, Guid ProductId, decimal? MinQty = null, decimal? MaxQty = null, Guid? PreferredSupplierId = null);

    /// <summary>Inline upsert min/max for a product on a warehouse (warehouse grid).</summary>
    [HttpPatch("stock-limits")]
    [RequirePermission(Permissions.WarehouseView, Permissions.DocumentsPost)]
    public async Task<ActionResult> LimitPatch([FromBody] StockLimitPatch input)
    {
        if (input.WarehouseId == Guid.Empty || input.ProductId == Guid.Empty)
            return BadRequest(new { message = "WarehouseId і ProductId обов'язкові" });
        if (input.MinQty is { } mn && mn < 0)
            return BadRequest(new { message = "MinQty ≥ 0" });
        if (input.MaxQty is { } mx && mx < 0)
            return BadRequest(new { message = "MaxQty ≥ 0" });

        var existing = await db.StockLimits.FirstOrDefaultAsync(l =>
            l.WarehouseId == input.WarehouseId && l.ProductId == input.ProductId);
        if (existing is null)
        {
            existing = new StockLimit
            {
                WarehouseId = input.WarehouseId,
                ProductId = input.ProductId,
                MinQty = input.MinQty ?? 0,
                MaxQty = input.MaxQty ?? Math.Max(input.MinQty ?? 0, 0),
                PreferredSupplierId = input.PreferredSupplierId
            };
            db.StockLimits.Add(existing);
        }
        else
        {
            if (input.MinQty is { } min) existing.MinQty = min;
            if (input.MaxQty is { } max) existing.MaxQty = max;
            if (input.PreferredSupplierId.HasValue) existing.PreferredSupplierId = input.PreferredSupplierId;
        }

        if (existing.MaxQty < existing.MinQty)
            existing.MaxQty = existing.MinQty;

        await db.SaveChangesAsync();
        await db.Entry(existing).Reference(l => l.Product).LoadAsync();
        return Ok(existing);
    }

    [HttpGet("stock-limits/low")]
    [RequirePermission(Permissions.WarehouseView, Permissions.ReportsView)]
    public async Task<ActionResult> LowStock([FromQuery] Guid? warehouseId) =>
        Ok(await limits.LowStockAsync(warehouseId));

    [HttpPost("stock-limits/auto-order")]
    [RequirePermission(Permissions.DocumentsPost)]
    public async Task<ActionResult> AutoOrder([FromBody] AutoOrderIn input)
    {
        try { return Ok(await limits.CreateAutoOrderAsync(input.WarehouseId, input.SupplierId, UserId(), sequences)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    public record AutoOrderIn(Guid WarehouseId, Guid SupplierId);

    // —— Shipping ——
    [HttpGet("shipments")]
    [RequirePermission(Permissions.IntegrationsManage, Permissions.DocumentsView)]
    public async Task<ActionResult> Shipments() => Ok(await shipping.ListAsync());

    [HttpPost("shipments")]
    [RequirePermission(Permissions.IntegrationsManage)]
    public async Task<ActionResult> CreateShip([FromBody] Shipment input)
    {
        try { return Ok(await shipping.CreateTtnAsync(input)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("shipments/track/{ttn}")]
    [RequirePermission(Permissions.IntegrationsManage, Permissions.DocumentsView)]
    public async Task<ActionResult> Track(string ttn) => Ok(await shipping.TrackAsync(ttn));

    [HttpGet("integrations/settings")]
    [RequirePermission(Permissions.IntegrationsManage, Permissions.SettingsManage)]
    public async Task<ActionResult> IntSettings()
    {
        var s = await shipping.SettingsAsync();
        static string Mask(string? v) => string.IsNullOrEmpty(v) ? "" : "********";
        return Ok(new
        {
            s.Id,
            novaPoshtaApiKey = Mask(s.NovaPoshtaApiKey),
            hasNovaPoshtaApiKey = !string.IsNullOrEmpty(s.NovaPoshtaApiKey),
            s.NovaPoshtaSenderCity,
            s.NovaPoshtaSenderWarehouse,
            ukrPoshtaToken = Mask(s.UkrPoshtaToken),
            hasUkrPoshtaToken = !string.IsNullOrEmpty(s.UkrPoshtaToken),
            smsApiKey = Mask(s.SmsApiKey),
            hasSmsApiKey = !string.IsNullOrEmpty(s.SmsApiKey),
            privatToken = Mask(s.PrivatToken),
            hasPrivatToken = !string.IsNullOrEmpty(s.PrivatToken),
            monobankToken = Mask(s.MonobankToken),
            hasMonobankToken = !string.IsNullOrEmpty(s.MonobankToken),
            s.UseMockIntegrations,
            s.EmailFrom
        });
    }

    [HttpPut("integrations/settings")]
    [RequirePermission(Permissions.IntegrationsManage, Permissions.SettingsManage)]
    public async Task<ActionResult> IntSettingsSave([FromBody] IntegrationSettings s)
    {
        var cur = await db.IntegrationSettings.FirstOrDefaultAsync();
        if (cur is null)
        {
            cur = new IntegrationSettings { UseMockIntegrations = true };
            db.IntegrationSettings.Add(cur);
        }
        shipping.ProtectInto(cur, s);
        await db.SaveChangesAsync();
        return await IntSettings();
    }

    // —— Marketplace ——
    [HttpGet("marketplace/connections")]
    [RequirePermission(Permissions.IntegrationsManage)]
    public async Task<ActionResult> MpConn() => Ok(await market.ConnectionsAsync());

    [HttpPost("marketplace/connections")]
    [RequirePermission(Permissions.IntegrationsManage)]
    public async Task<ActionResult> MpConnect([FromBody] MarketplaceConnection c) => Ok(await market.ConnectAsync(c));

    [HttpPost("marketplace/connections/{id:guid}/sync")]
    [RequirePermission(Permissions.IntegrationsManage)]
    public async Task<ActionResult> MpSync(Guid id)
    {
        try { return Ok(await market.SyncAsync(id)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("marketplace/orders")]
    [RequirePermission(Permissions.IntegrationsManage, Permissions.DocumentsView)]
    public async Task<ActionResult> MpOrders([FromQuery] string? status = null) => Ok(await market.OrdersAsync(status));

    [HttpPost("marketplace/orders/{id:guid}/import")]
    [RequirePermission(Permissions.IntegrationsManage, Permissions.DocumentsPost)]
    public async Task<ActionResult> MpImport(Guid id, [FromBody] MpImportIn input)
    {
        try
        {
            return Ok(await market.ImportOrderToSaleAsync(id, input.WarehouseId, UserId(), sequences, input.CreatePartner ?? true));
        }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    public record MpImportIn(Guid WarehouseId, bool? CreatePartner = true);

    // —— Messaging ——
    [HttpGet("messaging/campaigns")]
    [RequirePermission(Permissions.PartnersEdit)]
    public async Task<ActionResult> Campaigns() => Ok(await messaging.CampaignsAsync());

    [HttpPost("messaging/campaigns")]
    [RequirePermission(Permissions.PartnersEdit)]
    public async Task<ActionResult> SendCampaign([FromBody] CampaignIn input) =>
        Ok(await messaging.SendCampaignAsync(input.Name, input.Channel, input.Body, input.PartnerIds));

    public record CampaignIn(string Name, MessageChannel Channel, string Body, List<Guid>? PartnerIds);

    // —— Bank ——
    [HttpGet("bank/statements")]
    [RequirePermission(Permissions.FinanceView)]
    public async Task<ActionResult> BankList() => Ok(await bank.ListAsync());

    [HttpPost("bank/import")]
    [RequirePermission(Permissions.FinanceEdit)]
    public async Task<ActionResult> BankImport([FromBody] BankImportIn input) =>
        Ok(await bank.ImportMockAsync(input.Provider, input.Count));

    [HttpPost("bank/match")]
    [RequirePermission(Permissions.FinanceEdit)]
    public async Task<ActionResult> BankMatch() => Ok(new { matched = await bank.AutoMatchAsync() });

    public record BankImportIn(BankProvider Provider, int Count = 5);

    // —— Tax ——
    [HttpGet("tax/invoices")]
    [RequirePermission(Permissions.FinanceView, Permissions.FinanceEdit)]
    public async Task<ActionResult> TaxList() => Ok(await tax.ListAsync());

    [HttpPost("tax/invoices")]
    [RequirePermission(Permissions.FinanceEdit)]
    public async Task<ActionResult> TaxCreate([FromBody] TaxIn input)
    {
        try { return Ok(await tax.CreateFromDocumentAsync(input.DocumentId, input.VatRate)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    public record TaxIn(Guid DocumentId, decimal VatRate = 20);
}
