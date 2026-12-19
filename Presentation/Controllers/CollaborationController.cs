using Aligno.Application.Common;
using Aligno.Application.DTOs.Collaboration;
using Aligno.Application.Interfaces;
using Aligno.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aligno.Presentation.Controllers;

/// <summary>Nhóm 7: Cộng tác — Bình luận @mention, Tệp đính kèm &amp; Activity Logs (UC-31..UC-33, BR-11)</summary>
[ApiController]
[Authorize]
[Route("api/v1")]
public class CollaborationController : ControllerBase
{
    private readonly CollaborationService _collabService;
    private readonly ICurrentUserService _currentUser;

    public CollaborationController(CollaborationService collabService, ICurrentUserService currentUser)
    {
        _collabService = collabService;
        _currentUser = currentUser;
    }

    [HttpGet("tasks/{taskId:guid}/comments")]
    public async Task<ActionResult<ApiResponse<List<TaskCommentDto>>>> GetComments(
        Guid taskId, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
    {
        var paged = await _collabService.GetCommentsAsync(_currentUser.RequiredUserId, taskId, page, pageSize, ct);
        return Ok(ApiResponse<List<TaskCommentDto>>.Ok(paged.Items, paged.Meta));
    }

    /// <summary>[UC-31 | PRJ:Viewer+] Tạo bình luận mới (tự parse @mention và đẩy Realtime SignalR)</summary>
    [HttpPost("tasks/{taskId:guid}/comments")]
    public async Task<ActionResult<ApiResponse<TaskCommentDto>>> CreateComment(
        Guid taskId, [FromBody] CreateCommentRequest req, CancellationToken ct)
    {
        var result = await _collabService.CreateCommentAsync(_currentUser.RequiredUserId, taskId, req, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<TaskCommentDto>.Ok(result));
    }

    [HttpPut("comments/{commentId:guid}")]
    public async Task<ActionResult<ApiResponse<TaskCommentDto>>> UpdateComment(
        Guid commentId, [FromBody] UpdateCommentRequest req, CancellationToken ct)
    {
        var result = await _collabService.UpdateCommentAsync(_currentUser.RequiredUserId, commentId, req, ct);
        return Ok(ApiResponse<TaskCommentDto>.Ok(result));
    }

    [HttpDelete("comments/{commentId:guid}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteComment(Guid commentId, CancellationToken ct)
    {
        await _collabService.DeleteCommentAsync(_currentUser.RequiredUserId, commentId, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã xóa bình luận." }));
    }

    [HttpGet("tasks/{taskId:guid}/attachments")]
    public async Task<ActionResult<ApiResponse<List<TaskAttachmentDto>>>> GetAttachments(Guid taskId, CancellationToken ct)
    {
        var result = await _collabService.GetAttachmentsAsync(_currentUser.RequiredUserId, taskId, ct);
        return Ok(ApiResponse<List<TaskAttachmentDto>>.Ok(result));
    }

    /// <summary>[UC-32 | PRJ:Member+] Tải lên tệp minh chứng (whitelist định dạng, tối đa 20MB — BR-11)</summary>
    [HttpPost("tasks/{taskId:guid}/attachments")]
    [RequestSizeLimit(25_000_000)]
    public async Task<ActionResult<ApiResponse<TaskAttachmentDto>>> UploadAttachment(
        Guid taskId, IFormFile file, CancellationToken ct)
    {
        var result = await _collabService.UploadAttachmentAsync(_currentUser.RequiredUserId, taskId, file, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<TaskAttachmentDto>.Ok(result));
    }

    [HttpGet("attachments/{attachmentId:guid}/download")]
    public async Task<IActionResult> DownloadAttachment(Guid attachmentId, CancellationToken ct)
    {
        var (stream, contentType, fileName) = await _collabService.DownloadAttachmentAsync(_currentUser.RequiredUserId, attachmentId, ct);
        return File(stream, contentType, fileName);
    }

    [HttpDelete("attachments/{attachmentId:guid}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteAttachment(Guid attachmentId, CancellationToken ct)
    {
        await _collabService.DeleteAttachmentAsync(_currentUser.RequiredUserId, attachmentId, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã xóa tệp đính kèm." }));
    }

    [HttpGet("tasks/{taskId:guid}/activities")]
    public async Task<ActionResult<ApiResponse<List<ActivityLogDto>>>> GetTaskActivities(
        Guid taskId, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
    {
        var paged = await _collabService.GetTaskActivitiesAsync(_currentUser.RequiredUserId, taskId, page, pageSize, ct);
        return Ok(ApiResponse<List<ActivityLogDto>>.Ok(paged.Items, paged.Meta));
    }

    [HttpGet("projects/{projectId:guid}/activities")]
    public async Task<ActionResult<ApiResponse<List<ActivityLogDto>>>> GetProjectActivities(
        Guid projectId, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
    {
        var paged = await _collabService.GetProjectActivitiesAsync(_currentUser.RequiredUserId, projectId, page, pageSize, ct);
        return Ok(ApiResponse<List<ActivityLogDto>>.Ok(paged.Items, paged.Meta));
    }
}
