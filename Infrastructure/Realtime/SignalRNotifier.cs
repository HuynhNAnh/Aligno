using Aligno.Application.Interfaces;
using Microsoft.AspNetCore.SignalR;

namespace Aligno.Infrastructure.Realtime;

public class SignalRNotifier : IRealtimeNotifier
{
    private readonly IHubContext<ProjectBoardHub> _boardHub;
    private readonly IHubContext<NotificationHub> _notificationHub;
    private readonly ILogger<SignalRNotifier> _logger;

    public SignalRNotifier(
        IHubContext<ProjectBoardHub> boardHub,
        IHubContext<NotificationHub> notificationHub,
        ILogger<SignalRNotifier> logger)
    {
        _boardHub = boardHub;
        _notificationHub = notificationHub;
        _logger = logger;
    }

    public async Task SendToProjectAsync(Guid projectId, string eventName, object payload, CancellationToken ct = default)
    {
        try
        {
            await _boardHub.Clients.Group(ProjectBoardHub.ProjectGroup(projectId)).SendAsync(eventName, payload, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to broadcast SignalR event {Event} to project {ProjectId}", eventName, projectId);
        }
    }

    public async Task SendToTaskAsync(Guid taskId, string eventName, object payload, CancellationToken ct = default)
    {
        try
        {
            await _boardHub.Clients.Group(ProjectBoardHub.TaskGroup(taskId)).SendAsync(eventName, payload, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to broadcast SignalR event {Event} to task {TaskId}", eventName, taskId);
        }
    }

    public async Task SendToUserAsync(Guid userId, string eventName, object payload, CancellationToken ct = default)
    {
        try
        {
            await _notificationHub.Clients.Group(NotificationHub.UserGroup(userId)).SendAsync(eventName, payload, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to push SignalR event {Event} to user {UserId}", eventName, userId);
        }
    }
}
