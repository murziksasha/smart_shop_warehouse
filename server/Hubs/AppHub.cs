using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SoftForTorg.Server.Auth;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Hubs;

[Authorize]
public class AppHub : Hub
{
    public const string Route = "/hubs/app";

    private bool CanSubscribeStock() =>
        Context.User is { } u && (u.HasPermission(Permissions.WarehouseView)
                                   || u.HasPermission(Permissions.ProductsView)
                                   || u.HasPermission(Permissions.DocumentsView)
                                   || u.HasPermission(Permissions.PosUse));

    public Task JoinWarehouse(string warehouseId) =>
        CanSubscribeStock()
            ? Groups.AddToGroupAsync(Context.ConnectionId, $"wh:{warehouseId}")
            : Task.CompletedTask;

    public Task LeaveWarehouse(string warehouseId) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, $"wh:{warehouseId}");

    /// <summary>Subscribe to all warehouse stock events (warehouse list / multi-store).</summary>
    public Task JoinStockBroadcast() =>
        CanSubscribeStock()
            ? Groups.AddToGroupAsync(Context.ConnectionId, "stock:all")
            : Task.CompletedTask;

    public Task LeaveStockBroadcast() =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, "stock:all");

    public override async Task OnConnectedAsync()
    {
        var u = Context.User;
        if (u is not null)
        {
            if (CanSubscribeStock())
                await Groups.AddToGroupAsync(Context.ConnectionId, "stock:all");
            if (u.HasPermission(Permissions.DocumentsView) || u.HasPermission(Permissions.PosUse))
                await Groups.AddToGroupAsync(Context.ConnectionId, "docs:events");
            if (u.HasPermission(Permissions.ProductsView) || u.HasPermission(Permissions.PosUse))
                await Groups.AddToGroupAsync(Context.ConnectionId, "products:events");
        }
        await base.OnConnectedAsync();
    }
}

public record StockChangeEvent(
    Guid WarehouseId,
    Guid? TargetWarehouseId,
    string Message,
    string? DocumentNumber,
    int? DocumentType,
    string? Action,
    DateTime At
);

public interface IRealtimeNotifier
{
    Task NotifyStockChangedAsync(Guid warehouseId, string message, Guid? targetWarehouseId = null,
        string? documentNumber = null, int? documentType = null, string? action = null);
    Task NotifyDocumentAsync(string action, Guid documentId, string number, int status);
    Task NotifyProductChangedAsync(Guid productId, string action);
    Task NotifyToastAsync(string title, string body, string? link = null);
}

public class SignalRRealtimeNotifier(IHubContext<AppHub> hub) : IRealtimeNotifier
{
    public async Task NotifyStockChangedAsync(
        Guid warehouseId,
        string message,
        Guid? targetWarehouseId = null,
        string? documentNumber = null,
        int? documentType = null,
        string? action = null)
    {
        var payload = new StockChangeEvent(
            warehouseId,
            targetWarehouseId,
            message,
            documentNumber,
            documentType,
            action,
            DateTime.UtcNow);

        await hub.Clients.Group($"wh:{warehouseId}").SendAsync("stockChanged", payload);
        if (targetWarehouseId is { } tw && tw != warehouseId)
            await hub.Clients.Group($"wh:{tw}").SendAsync("stockChanged", payload);
        await hub.Clients.Group("stock:all").SendAsync("stockChanged", payload);
    }

    public Task NotifyDocumentAsync(string action, Guid documentId, string number, int status) =>
        hub.Clients.Group("docs:events").SendAsync("documentEvent", new
        {
            action,
            documentId,
            number,
            status,
            at = DateTime.UtcNow
        });

    public Task NotifyProductChangedAsync(Guid productId, string action) =>
        hub.Clients.Group("products:events").SendAsync("productChanged", new
        {
            productId,
            action,
            at = DateTime.UtcNow
        });

    public Task NotifyToastAsync(string title, string body, string? link = null) =>
        hub.Clients.Group("stock:all").SendAsync("toast", new { title, body, link, at = DateTime.UtcNow });
}
