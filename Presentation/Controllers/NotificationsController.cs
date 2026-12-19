using Aligno.Application.Common;
using Aligno.Application.DTOs.Notifications;
using Aligno.Application.Interfaces;
using Aligno.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aligno.Presentation.Controllers;

/// <summary>Nhóm 8: Thông báo In-app Realtime &amp; Cấu hình tùy chọn thông báo (UC-35, UC-36)</summary>
[ApiController]
[Authorize]
[Route("api/v1/notifications")]
public class NotificationsController : ControllerBase
{
    private readonly NotificationService _notificationService;
    private readonly ICurrentUserService _currentUser;

    public NotificationsController(NotificationService notificationService, ICurrentUserService currentUser)
    {
        _notificationService = notificationService;
        _currentUser = currentUser;
    }

    /// <summary>[UC-35] Lấy danh sách thông báo phân trang kèm tổng số chưa đọc</summary>
    [HttpGet]
    public async Task<ActionResult<ApiResponse<NotificationListResponseDto>>> GetNotifications(
        [FromQuery] bool unreadOnly = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var (data, meta) = await _notificationService.GetNotificationsAsync(_currentUser.RequiredUserId, unreadOnly, page, pageSize, ct);
        return Ok(ApiResponse<NotificationListResponseDto>.Ok(data, meta));
    }

    [HttpPatch("{notificationId:guid}/read")]
    public async Task<ActionResult<ApiResponse<object>>> MarkAsRead(Guid notificationId, CancellationToken ct)
    {
        var unreadCount = await _notificationService.MarkAsReadAsync(_currentUser.RequiredUserId, notificationId, ct);
        return Ok(ApiResponse<object>.Ok(new { unreadCount }));
    }

    [HttpPatch("read-all")]
    public async Task<ActionResult<ApiResponse<object>>> MarkAllAsRead(CancellationToken ct)
    {
        var unreadCount = await _notificationService.MarkAllAsReadAsync(_currentUser.RequiredUserId, ct);
        return Ok(ApiResponse<object>.Ok(new { unreadCount }));
    }

    [HttpGet("preferences")]
    public async Task<ActionResult<ApiResponse<List<NotificationPreferenceDto>>>> GetPreferences(CancellationToken ct)
    {
        var result = await _notificationService.GetPreferencesAsync(_currentUser.RequiredUserId, ct);
        return Ok(ApiResponse<List<NotificationPreferenceDto>>.Ok(result));
    }

    /// <summary>[UC-36] Cập nhật tùy chọn nhận thông báo In-app &amp; Email theo từng loại sự kiện</summary>
    [HttpPut("preferences")]
    public async Task<ActionResult<ApiResponse<List<NotificationPreferenceDto>>>> UpdatePreferences(
        [FromBody] UpdateNotificationPreferencesRequest req, CancellationToken ct)
    {
        var result = await _notificationService.UpdatePreferencesAsync(_currentUser.RequiredUserId, req, ct);
        return Ok(ApiResponse<List<NotificationPreferenceDto>>.Ok(result));
    }
}
