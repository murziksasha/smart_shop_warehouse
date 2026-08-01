using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace SoftForTorg.Server.Hubs;

[Authorize]
public class AppHub : Hub
{
    public const string Route = "/hubs/app";

    public Task JoinWarehouse(string warehouseId) =>
        Groups.AddToGroupAsync(Context.ConnectionId, $"wh:{warehouseId}");

    public Task LeaveWarehouse(string warehouseId) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, $"wh:{warehouseId}");
}

public interface IRealtimeNotifier
{
    Task NotifyStockChangedAsync(Guid warehouseId, string message);
    Task NotifyDocumentAsync(string action, Guid documentId, string number, int status);
    Task NotifyToastAsync(string title, string body, string? link = null);
}

public class SignalRRealtimeNotifier(IHubContext<AppHub> hub) : IRealtimeNotifier
{
    public Task NotifyStockChangedAsync(Guid warehouseId, string message) =>
        hub.Clients.Group($"wh:{warehouseId}").SendAsync("stockChanged", new
        {
            warehouseId,
            message,
            at = DateTime.UtcNow
        });

    public Task NotifyDocumentAsync(string action, Guid documentId, string number, int status) =>
        hub.Clients.All.SendAsync("documentEvent", new
        {
            action,
            documentId,
            number,
            status,
            at = DateTime.UtcNow
        });

    public Task NotifyToastAsync(string title, string body, string? link = null) =>
        hub.Clients.All.SendAsync("toast", new { title, body, link, at = DateTime.UtcNow });
}
