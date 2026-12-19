using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace DienChiNhanh.Api.Hubs;

/// <summary>
/// Kênh đẩy sự kiện thời gian thực tới các máy trạm đang mở khi dữ liệu nghiệp vụ thay đổi.
/// </summary>
[Authorize(Policy = "InternalStaff")]
public sealed class BranchHub : Hub
{
}

public interface IBranchRealtimeNotifier
{
    Task NotifyChangedAsync(string topic, string summary, string actorUsername, CancellationToken cancellationToken = default);
}

public sealed class SignalRBranchRealtimeNotifier : IBranchRealtimeNotifier
{
    private readonly IHubContext<BranchHub> _hubContext;

    public SignalRBranchRealtimeNotifier(IHubContext<BranchHub> hubContext)
    {
        _hubContext = hubContext;
    }

    public Task NotifyChangedAsync(
        string topic,
        string summary,
        string actorUsername,
        CancellationToken cancellationToken = default)
    {
        return _hubContext.Clients.All.SendAsync(
            "BranchDataChanged",
            new
            {
                topic,
                summary,
                actor = actorUsername,
                changedAtUtc = DateTime.UtcNow
            },
            cancellationToken);
    }
}
