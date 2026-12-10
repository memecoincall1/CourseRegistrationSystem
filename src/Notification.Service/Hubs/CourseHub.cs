using Microsoft.AspNetCore.SignalR;

namespace Notification.Service.Hubs;

public class CourseHub(ILogger<CourseHub> logger) : Hub
{
    public override async Task OnConnectedAsync()
    {
        logger.LogInformation("Client đã kết nối tới SignalR Hub. ConnectionId: {ConnectionId}", Context.ConnectionId);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        logger.LogInformation("Client ngắt kết nối khỏi SignalR Hub. ConnectionId: {ConnectionId}", Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }
}