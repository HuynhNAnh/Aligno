using Aligno.Application.Common;
using Aligno.Application.DTOs.Notifications;
using Aligno.Application.Interfaces;
using Aligno.Domain.Entities;
using Aligno.Domain.Enums;
using Aligno.Domain.Exceptions;
using Aligno.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.Services;

public class NotificationService
{
    private readonly AlignoDbContext _db;
    private readonly IRealtimeNotifier _realtime;

    public NotificationService(AlignoDbContext db, IRealtimeNotifier realtime)
    {
        _db = db;
        _realtime = realtime;
    }

    public async Task<(NotificationListResponseDto Data, PaginationMeta Meta)> GetNotificationsAsync(
        Guid userId,
        bool unreadOnly = false,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var unreadCount = await _db.Notifications.AsNoTracking()
            .CountAsync(n => n.RecipientId == userId && !n.IsRead, ct);

        var query = _db.Notifications.AsNoTracking()
            .Where(n => n.RecipientId == userId);

        if (unreadOnly)
            query = query.Where(n => !n.IsRead);

        var total = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(n => n.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(n => new NotificationDto(
                n.Id, n.WorkspaceId, n.ProjectId, n.TaskId,
                n.EventType, n.Title, n.Message, n.ActionUrl,
                n.IsRead, n.ReadAt, n.CreatedAt))
            .ToListAsync(ct);

        var meta = new PaginationMeta
        {
            Page = page,
            PageSize = pageSize,
            TotalItems = total,
            TotalPages = (int)Math.Ceiling(total / (double)pageSize)
        };

        return (new NotificationListResponseDto(unreadCount, items), meta);
    }

    public async Task<int> MarkAsReadAsync(Guid userId, Guid notificationId, CancellationToken ct = default)
    {
        var notif = await _db.Notifications
            .FirstOrDefaultAsync(n => n.Id == notificationId && n.RecipientId == userId, ct)
            ?? throw new NotFoundException("Không tìm thấy thông báo.");

        if (!notif.IsRead)
        {
            notif.IsRead = true;
            notif.ReadAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
        }

        var unreadCount = await _db.Notifications.AsNoTracking()
            .CountAsync(n => n.RecipientId == userId && !n.IsRead, ct);

        await _realtime.SendToUserAsync(userId, "UnreadCountUpdated", new { unreadCount }, ct);
        return unreadCount;
    }

    public async Task<int> MarkAllAsReadAsync(Guid userId, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        await _db.Notifications
            .Where(n => n.RecipientId == userId && !n.IsRead)
            .ExecuteUpdateAsync(s => s
                .SetProperty(n => n.IsRead, true)
                .SetProperty(n => n.ReadAt, now), ct);

        await _realtime.SendToUserAsync(userId, "UnreadCountUpdated", new { unreadCount = 0 }, ct);
        return 0;
    }

    public async Task<List<NotificationPreferenceDto>> GetPreferencesAsync(Guid userId, CancellationToken ct = default)
    {
        var existing = await _db.NotificationPreferences.AsNoTracking()
            .Where(p => p.UserId == userId)
            .ToDictionaryAsync(p => p.EventType, ct);

        return Enum.GetValues<NotificationEventType>()
            .Select(et => existing.TryGetValue(et, out var p)
                ? new NotificationPreferenceDto(et, p.EnableInApp, p.EnableEmail)
                : new NotificationPreferenceDto(et, true, true))
            .ToList();
    }

    public async Task<List<NotificationPreferenceDto>> UpdatePreferencesAsync(
        Guid userId, UpdateNotificationPreferencesRequest req, CancellationToken ct = default)
    {
        var existing = await _db.NotificationPreferences
            .Where(p => p.UserId == userId)
            .ToDictionaryAsync(p => p.EventType, ct);

        foreach (var item in req.Preferences)
        {
            if (existing.TryGetValue(item.EventType, out var pref))
            {
                pref.EnableInApp = item.EnableInApp;
                pref.EnableEmail = item.EnableEmail;
            }
            else
            {
                _db.NotificationPreferences.Add(new NotificationPreference
                {
                    UserId = userId,
                    EventType = item.EventType,
                    EnableInApp = item.EnableInApp,
                    EnableEmail = item.EnableEmail
                });
            }
        }

        await _db.SaveChangesAsync(ct);
        return await GetPreferencesAsync(userId, ct);
    }
}
