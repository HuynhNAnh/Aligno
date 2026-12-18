using Aligno.Application.Interfaces;
using Aligno.Domain.Entities;
using Aligno.Domain.Enums;
using Aligno.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.Services;

public class NotificationDispatcher : INotificationDispatcher
{
    private readonly AlignoDbContext _db;
    private readonly IRealtimeNotifier _realtime;
    private readonly IEmailService _email;

    public NotificationDispatcher(AlignoDbContext db, IRealtimeNotifier realtime, IEmailService email)
    {
        _db = db;
        _realtime = realtime;
        _email = email;
    }

    public async Task NotifyAsync(
        Guid recipientId,
        NotificationEventType eventType,
        string title,
        string message,
        string? actionUrl = null,
        Guid? workspaceId = null,
        Guid? projectId = null,
        Guid? taskId = null,
        CancellationToken ct = default)
    {
        var pref = await _db.NotificationPreferences.AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == recipientId && p.EventType == eventType, ct);

        var enableInApp = pref?.EnableInApp ?? true;
        var enableEmail = pref?.EnableEmail ?? true;

        if (!enableInApp && !enableEmail) return;

        Notification? notification = null;
        if (enableInApp)
        {
            notification = new Notification
            {
                RecipientId = recipientId,
                WorkspaceId = workspaceId,
                ProjectId = projectId,
                TaskId = taskId,
                EventType = eventType,
                Title = title,
                Message = message,
                ActionUrl = actionUrl,
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            };
            _db.Notifications.Add(notification);
            await _db.SaveChangesAsync(ct);

            var unreadCount = await _db.Notifications.AsNoTracking()
                .CountAsync(n => n.RecipientId == recipientId && !n.IsRead, ct);

            await _realtime.SendToUserAsync(recipientId, "NotificationReceived", new
            {
                notification = new
                {
                    notification.Id,
                    notification.EventType,
                    notification.Title,
                    notification.Message,
                    notification.ActionUrl,
                    notification.WorkspaceId,
                    notification.ProjectId,
                    notification.TaskId,
                    notification.IsRead,
                    notification.CreatedAt
                },
                unreadCount
            }, ct);
        }

        if (enableEmail)
        {
            var email = await _db.Users.AsNoTracking()
                .Where(u => u.Id == recipientId && u.Status == UserStatus.Active)
                .Select(u => u.Email)
                .FirstOrDefaultAsync(ct);

            if (!string.IsNullOrWhiteSpace(email))
            {
                await _email.SendAsync(email, $"[Aligno] {title}", $"<p>{System.Net.WebUtility.HtmlEncode(message)}</p>", ct);
                if (notification is not null)
                {
                    notification.EmailSentAt = DateTime.UtcNow;
                    await _db.SaveChangesAsync(ct);
                }
            }
        }
    }
}
