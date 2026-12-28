using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using RiceMill.Application.Common;

namespace RiceMill.API;

[Authorize]
public class OrderHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var userId = Context.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (!string.IsNullOrEmpty(userId))
            await Groups.AddToGroupAsync(Context.ConnectionId, $"user:{userId}");
        if (Context.User?.IsInRole("Admin") == true || Context.User?.IsInRole("Staff") == true)
            await Groups.AddToGroupAsync(Context.ConnectionId, "staff");
        await base.OnConnectedAsync();
    }
}

public class SignalRRealtimeNotifier(IHubContext<OrderHub> hub) : IRealtimeNotifier
{
    public async Task OrderUpdatedAsync(Guid userId, OrderDto order)
    {
        await hub.Clients.Group($"user:{userId}").SendAsync("OrderUpdated", order);
        await hub.Clients.Group("staff").SendAsync("OrderUpdated", order);
    }

    public async Task LedgerUpdatedAsync(Guid userId, LedgerSummaryDto summary)
    {
        await hub.Clients.Group($"user:{userId}").SendAsync("LedgerUpdated", summary);
        await hub.Clients.Group("staff").SendAsync("LedgerUpdated", summary);
    }

    public Task StockUpdatedAsync(Guid productId, decimal stockKg)
        => hub.Clients.All.SendAsync("StockUpdated", new { productId, stockKg });
}
