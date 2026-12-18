using System.Security.Claims;
using Aligno.Application.Interfaces;
using Aligno.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.Realtime;

[Authorize]
public class ProjectBoardHub : Hub
{
    private readonly IPermissionService _permissions;
    private readonly AlignoDbContext _db;
    private readonly PresenceTracker _presence;

    public ProjectBoardHub(IPermissionService permissions, AlignoDbContext db, PresenceTracker presence)
    {
        _permissions = permissions;
        _db = db;
        _presence = presence;
    }

    public static string ProjectGroup(Guid projectId) => $"project:{projectId}";
    public static string TaskGroup(Guid taskId) => $"task:{taskId}";

    private Guid GetUserId()
    {
        var raw = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? Context.User?.FindFirstValue("sub");
        return Guid.TryParse(raw, out var id) ? id : throw new HubException("Unauthorized");
    }

    public async Task JoinProjectBoard(Guid projectId)
    {
        var userId = GetUserId();
        if (!await _permissions.CanViewProjectAsync(userId, projectId))
        {
            throw new HubException("Forbidden: You do not have access to this project.");
        }

        var user = await _db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new OnlineUserInfo(u.Id, u.FullName, u.AvatarUrl))
            .FirstOrDefaultAsync()
            ?? new OnlineUserInfo(userId, Context.User?.Identity?.Name ?? "User", null);

        var groupName = ProjectGroup(projectId);
        await Groups.AddToGroupAsync(Context.ConnectionId, groupName);

        var onlineUsers = _presence.JoinProject(projectId, Context.ConnectionId, user);
        await Clients.Group(groupName).SendAsync("UserPresenceChanged", new { projectId, onlineUsers });
    }

    public async Task LeaveProjectBoard(Guid projectId)
    {
        var groupName = ProjectGroup(projectId);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, groupName);
        var onlineUsers = _presence.LeaveProject(projectId, Context.ConnectionId);
        await Clients.Group(groupName).SendAsync("UserPresenceChanged", new { projectId, onlineUsers });
    }

    public async Task JoinTaskDetail(Guid taskId)
    {
        var userId = GetUserId();
        var projectId = await _db.Tasks.AsNoTracking()
            .Where(t => t.Id == taskId)
            .Select(t => (Guid?)t.ProjectId)
            .FirstOrDefaultAsync();

        if (projectId is null || !await _permissions.CanViewProjectAsync(userId, projectId.Value))
        {
            throw new HubException("Forbidden: You do not have access to this task.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, TaskGroup(taskId));
    }

    public async Task LeaveTaskDetail(Guid taskId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, TaskGroup(taskId));
    }

    public async Task SendTypingIndicator(Guid taskId, bool isTyping)
    {
        var userId = GetUserId();
        var fullName = Context.User?.FindFirstValue(ClaimTypes.Name) ?? "Thành viên";
        await Clients.OthersInGroup(TaskGroup(taskId)).SendAsync("UserTyping", new
        {
            taskId,
            userId,
            fullName,
            isTyping
        });
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var affected = _presence.Disconnect(Context.ConnectionId);
        foreach (var (projectId, onlineUsers) in affected)
        {
            await Clients.Group(ProjectGroup(projectId)).SendAsync("UserPresenceChanged", new { projectId, onlineUsers });
        }

        await base.OnDisconnectedAsync(exception);
    }
}
