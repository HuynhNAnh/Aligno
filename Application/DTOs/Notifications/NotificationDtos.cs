using Aligno.Domain.Enums;

namespace Aligno.Application.DTOs.Notifications;

public record NotificationDto(
    Guid Id,
    Guid? WorkspaceId,
    Guid? ProjectId,
    Guid? TaskId,
    NotificationEventType EventType,
    string Title,
    string Message,
    string? ActionUrl,
    bool IsRead,
    DateTime? ReadAt,
    DateTime CreatedAt);

public record NotificationListResponseDto(
    int UnreadCount,
    List<NotificationDto> Items);

public record NotificationPreferenceDto(
    NotificationEventType EventType,
    bool EnableInApp,
    bool EnableEmail);

public record UpdateNotificationPreferencesRequest(
    List<NotificationPreferenceDto> Preferences);
