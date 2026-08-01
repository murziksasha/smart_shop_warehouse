using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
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
    public async Task<ActionResult> LocList([FromQuery] Guid? warehouseId) => Ok(await locations.ListAsync(warehouseId));

    [HttpPost("locations")]
    public async Task<ActionResult> LocCreate([FromBody] LocIn input) =>
        Ok(await locations.CreateAsync(input.WarehouseId, input.Code, input.Name));

    [HttpPost("locations/assign")]
    public async Task<ActionResult> LocAssign([FromBody] LocAssignIn input)
    {
        await locations.AssignAsync(input.WarehouseId, input.ProductId, input.StorageLocationId, input.Quantity);
        return Ok(new { ok = true });
    }

    [HttpGet("locations/map")]
    public async Task<ActionResult> LocMap([FromQuery] Guid warehouseId) => Ok(await locations.MapAsync(warehouseId));

    public record LocIn(Guid WarehouseId, string Code, string? Name);
    public record LocAssignIn(Guid WarehouseId, Guid ProductId, Guid StorageLocationId, decimal Quantity);

    // —— Serials ——
    [HttpGet("serials")]
    public async Task<ActionResult> SerialList([FromQuery] Guid? productId, [FromQuery] SerialStatus? status) =>
        Ok(await serials.ListAsync(productId, status));

    [HttpGet("serials/{serial}")]
    public async Task<ActionResult> SerialGet(string serial)
    {
        var s = await serials.FindAsync(serial);
        return s is null ? NotFound(new { message = "S/N не знайдено" }) : Ok(s);
    }

    [HttpPost("serials")]
    public async Task<ActionResult> SerialReg([FromBody] SerialIn input)
    {
        try { return Ok(await serials.RegisterAsync(input.ProductId, input.Serial, input.WarehouseId, input.WarrantyMonths)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("serials/{serial}/sell")]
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
    public async Task<ActionResult> RepairList() => Ok(await repairs.ListAsync());

    [HttpPost("repairs")]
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
    public async Task<ActionResult> RepairStatus(Guid id, [FromBody] RepairStatusIn input)
    {
        try { return Ok(await repairs.UpdateStatusAsync(id, input.Status, input.Diagnosis, input.WorkDone, input.LaborCost)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("repairs/{id:guid}/parts")]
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
    public async Task<ActionResult> TechCards() => Ok(await production.ListCardsAsync());

    [HttpPost("production/tech-cards")]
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
    public async Task<ActionResult> ProdOrders() => Ok(await production.ListOrdersAsync());

    [HttpPost("production/orders")]
    public async Task<ActionResult> ProdCreate([FromBody] ProdOrderIn input)
    {
        try { return Ok(await production.CreateOrderAsync(input.TechCardId, input.WarehouseId, input.PlannedQty, UserId())); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("production/orders/{id:guid}/produce")]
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
    public async Task<ActionResult> PayPeriods() => Ok(await payroll.ListAsync());

    [HttpPost("payroll/calculate")]
    public async Task<ActionResult> PayCalc([FromBody] PayCalcIn input) =>
        Ok(await payroll.CalculateAsync(input.From, input.To));

    [HttpPost("payroll/rules")]
    public async Task<ActionResult> PayRule([FromBody] PayrollRule rule) => Ok(await payroll.SaveRuleAsync(rule));

    [HttpGet("payroll/rules")]
    public async Task<ActionResult> PayRules() => Ok(await db.PayrollRules.ToListAsync());

    public record PayCalcIn(DateTime From, DateTime To);

    // —— Stock limits ——
    [HttpGet("stock-limits")]
    public async Task<ActionResult> Limits() => Ok(await db.StockLimits.Include(l => l.Product).ToListAsync());

    [HttpPost("stock-limits")]
    public async Task<ActionResult> LimitUpsert([FromBody] StockLimit limit) => Ok(await limits.UpsertAsync(limit));

    [HttpGet("stock-limits/low")]
    public async Task<ActionResult> LowStock() => Ok(await limits.LowStockAsync());

    [HttpPost("stock-limits/auto-order")]
    public async Task<ActionResult> AutoOrder([FromBody] AutoOrderIn input)
    {
        try { return Ok(await limits.CreateAutoOrderAsync(input.WarehouseId, input.SupplierId, UserId(), sequences)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    public record AutoOrderIn(Guid WarehouseId, Guid SupplierId);

    // —— Shipping ——
    [HttpGet("shipments")]
    public async Task<ActionResult> Shipments() => Ok(await shipping.ListAsync());

    [HttpPost("shipments")]
    public async Task<ActionResult> CreateShip([FromBody] Shipment input)
    {
        try { return Ok(await shipping.CreateTtnAsync(input)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("shipments/track/{ttn}")]
    public async Task<ActionResult> Track(string ttn) => Ok(await shipping.TrackAsync(ttn));

    [HttpGet("integrations/settings")]
    public async Task<ActionResult> IntSettings() => Ok(await shipping.SettingsAsync());

    [HttpPut("integrations/settings")]
    public async Task<ActionResult> IntSettingsSave([FromBody] IntegrationSettings s)
    {
        var cur = await shipping.SettingsAsync();
        cur.NovaPoshtaApiKey = s.NovaPoshtaApiKey;
        cur.NovaPoshtaSenderCity = s.NovaPoshtaSenderCity;
        cur.NovaPoshtaSenderWarehouse = s.NovaPoshtaSenderWarehouse;
        cur.UkrPoshtaToken = s.UkrPoshtaToken;
        cur.SmsApiKey = s.SmsApiKey;
        cur.PrivatToken = s.PrivatToken;
        cur.MonobankToken = s.MonobankToken;
        cur.UseMockIntegrations = s.UseMockIntegrations;
        cur.EmailFrom = s.EmailFrom;
        await db.SaveChangesAsync();
        return Ok(cur);
    }

    // —— Marketplace ——
    [HttpGet("marketplace/connections")]
    public async Task<ActionResult> MpConn() => Ok(await market.ConnectionsAsync());

    [HttpPost("marketplace/connections")]
    public async Task<ActionResult> MpConnect([FromBody] MarketplaceConnection c) => Ok(await market.ConnectAsync(c));

    [HttpPost("marketplace/connections/{id:guid}/sync")]
    public async Task<ActionResult> MpSync(Guid id)
    {
        try { return Ok(await market.SyncAsync(id)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("marketplace/orders")]
    public async Task<ActionResult> MpOrders([FromQuery] string? status = null) => Ok(await market.OrdersAsync(status));

    [HttpPost("marketplace/orders/{id:guid}/import")]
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
    public async Task<ActionResult> Campaigns() => Ok(await messaging.CampaignsAsync());

    [HttpPost("messaging/campaigns")]
    public async Task<ActionResult> SendCampaign([FromBody] CampaignIn input) =>
        Ok(await messaging.SendCampaignAsync(input.Name, input.Channel, input.Body, input.PartnerIds));

    public record CampaignIn(string Name, MessageChannel Channel, string Body, List<Guid>? PartnerIds);

    // —— Bank ——
    [HttpGet("bank/statements")]
    public async Task<ActionResult> BankList() => Ok(await bank.ListAsync());

    [HttpPost("bank/import")]
    public async Task<ActionResult> BankImport([FromBody] BankImportIn input) =>
        Ok(await bank.ImportMockAsync(input.Provider, input.Count));

    [HttpPost("bank/match")]
    public async Task<ActionResult> BankMatch() => Ok(new { matched = await bank.AutoMatchAsync() });

    public record BankImportIn(BankProvider Provider, int Count = 5);

    // —— Tax ——
    [HttpGet("tax/invoices")]
    public async Task<ActionResult> TaxList() => Ok(await tax.ListAsync());

    [HttpPost("tax/invoices")]
    public async Task<ActionResult> TaxCreate([FromBody] TaxIn input)
    {
        try { return Ok(await tax.CreateFromDocumentAsync(input.DocumentId, input.VatRate)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    public record TaxIn(Guid DocumentId, decimal VatRate = 20);
}
