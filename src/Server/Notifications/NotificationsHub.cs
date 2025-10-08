using Microsoft.AspNetCore.SignalR;

namespace Helpdesk.Server.Notifications;

public class NotificationsHub : Hub
{
    public async Task Register(Guid userId, Guid customerAccountId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, $"user:{userId}");
        await Groups.AddToGroupAsync(Context.ConnectionId, $"tenant:{customerAccountId}");
    }
}

public interface IRealtimeNotifier
{
    Task NotifyTicketUpdatedAsync(Guid customerAccountId, string message, CancellationToken ct = default);
    Task NotifyTicketAssignedAsync(Guid userId, string message, CancellationToken ct = default);
}

public class SignalRRealtimeNotifier(IHubContext<NotificationsHub> hub) : IRealtimeNotifier
{
    public Task NotifyTicketUpdatedAsync(Guid customerAccountId, string message, CancellationToken ct = default)
        => hub.Clients.Group($"tenant:{customerAccountId}").SendAsync("Notify", "ticket.updated", message, ct);

    public Task NotifyTicketAssignedAsync(Guid userId, string message, CancellationToken ct = default)
        => hub.Clients.Group($"user:{userId}").SendAsync("Notify", "ticket.assigned", message, ct);
}

