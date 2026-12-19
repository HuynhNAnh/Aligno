using Aligno.Application.Common;
using Aligno.Application.DTOs.Workspaces;
using Aligno.Application.Interfaces;
using Aligno.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aligno.Presentation.Controllers;

/// <summary>Nhóm 2: Xem trước, Chấp nhận &amp; Từ chối Lời mời (UC-10, BR-12)</summary>
[ApiController]
[Route("api/v1/invitations")]
public class InvitationsController : ControllerBase
{
    private readonly InvitationService _invitationService;
    private readonly ICurrentUserService _currentUser;

    public InvitationsController(InvitationService invitationService, ICurrentUserService currentUser)
    {
        _invitationService = invitationService;
        _currentUser = currentUser;
    }

    /// <summary>[UC-10 | Auth] Danh sách lời mời đang chờ xử lý gửi tới email của tôi</summary>
    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<List<InvitationDto>>>> GetMyPending(CancellationToken ct)
    {
        var result = await _invitationService.GetMyPendingInvitationsAsync(_currentUser.RequiredUserId, ct);
        return Ok(ApiResponse<List<InvitationDto>>.Ok(result));
    }

    /// <summary>[UC-10 | Auth] Chấp nhận lời mời trực tiếp theo ID (từ thông báo chuông / Onboarding)</summary>
    [HttpPost("by-id/{invitationId:guid}/accept")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<InvitationDto>>> AcceptById(Guid invitationId, CancellationToken ct)
    {
        var result = await _invitationService.AcceptInvitationByIdAsync(_currentUser.RequiredUserId, invitationId, ct);
        return Ok(ApiResponse<InvitationDto>.Ok(result));
    }

    /// <summary>[UC-10 | Auth] Từ chối lời mời trực tiếp theo ID (từ thông báo chuông / Onboarding)</summary>
    [HttpPost("by-id/{invitationId:guid}/decline")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<object>>> DeclineById(Guid invitationId, CancellationToken ct)
    {
        await _invitationService.DeclineInvitationByIdAsync(_currentUser.RequiredUserId, invitationId, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã từ chối lời mời." }));
    }

    /// <summary>[UC-10 | Public] Xem thông tin lời mời trước khi chấp nhận</summary>
    [HttpGet("{token}")]
    [AllowAnonymous]
    public async Task<ActionResult<ApiResponse<InvitationDto>>> Preview(string token, CancellationToken ct)
    {
        var result = await _invitationService.PreviewInvitationAsync(token, ct);
        return Ok(ApiResponse<InvitationDto>.Ok(result));
    }

    /// <summary>[UC-10 | Auth] Chấp nhận lời mời gia nhập Workspace / Dự án</summary>
    [HttpPost("{token}/accept")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<InvitationDto>>> Accept(string token, CancellationToken ct)
    {
        var result = await _invitationService.AcceptInvitationAsync(_currentUser.RequiredUserId, token, ct);
        return Ok(ApiResponse<InvitationDto>.Ok(result));
    }

    /// <summary>[UC-10 | Auth] Từ chối lời mời</summary>
    [HttpPost("{token}/decline")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<object>>> Decline(string token, CancellationToken ct)
    {
        await _invitationService.DeclineInvitationAsync(_currentUser.RequiredUserId, token, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã từ chối lời mời." }));
    }
}
