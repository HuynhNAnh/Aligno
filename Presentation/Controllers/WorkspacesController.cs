using Aligno.Application.Common;
using Aligno.Application.DTOs.Workspaces;
using Aligno.Application.Interfaces;
using Aligno.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aligno.Presentation.Controllers;

/// <summary>Nhóm 2: Quản lý Không gian làm việc Multi-Workspace, Thành viên &amp; Lời mời (UC-06..UC-09, BR-01, BR-10, BR-12)</summary>
[ApiController]
[Authorize]
[Route("api/v1/workspaces")]
public class WorkspacesController : ControllerBase
{
    private readonly WorkspaceService _workspaceService;
    private readonly InvitationService _invitationService;
    private readonly ICurrentUserService _currentUser;

    public WorkspacesController(
        WorkspaceService workspaceService,
        InvitationService invitationService,
        ICurrentUserService currentUser)
    {
        _workspaceService = workspaceService;
        _invitationService = invitationService;
        _currentUser = currentUser;
    }

    /// <summary>[UC-10] Danh sách các Workspace người dùng đang tham gia</summary>
    [HttpGet]
    public async Task<ActionResult<ApiResponse<List<WorkspaceDto>>>> GetMyWorkspaces(CancellationToken ct)
    {
        var result = await _workspaceService.GetMyWorkspacesAsync(_currentUser.RequiredUserId, ct);
        return Ok(ApiResponse<List<WorkspaceDto>>.Ok(result));
    }

    /// <summary>[UC-06] Tạo Workspace mới (tự gán vai trò Workspace Owner)</summary>
    [HttpPost]
    public async Task<ActionResult<ApiResponse<WorkspaceDto>>> Create([FromBody] CreateWorkspaceRequest req, CancellationToken ct)
    {
        var result = await _workspaceService.CreateWorkspaceAsync(_currentUser.RequiredUserId, req, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<WorkspaceDto>.Ok(result));
    }

    [HttpGet("{workspaceId:guid}")]
    public async Task<ActionResult<ApiResponse<WorkspaceDto>>> GetDetail(Guid workspaceId, CancellationToken ct)
    {
        var result = await _workspaceService.GetWorkspaceDetailAsync(_currentUser.RequiredUserId, workspaceId, ct);
        return Ok(ApiResponse<WorkspaceDto>.Ok(result));
    }

    [HttpPut("{workspaceId:guid}")]
    public async Task<ActionResult<ApiResponse<WorkspaceDto>>> Update(Guid workspaceId, [FromBody] UpdateWorkspaceRequest req, CancellationToken ct)
    {
        var result = await _workspaceService.UpdateWorkspaceAsync(_currentUser.RequiredUserId, workspaceId, req, ct);
        return Ok(ApiResponse<WorkspaceDto>.Ok(result));
    }

    /// <summary>[UC-08 | WS:Owner] Chuyển nhượng quyền Workspace Owner (BR-01)</summary>
    [HttpPost("{workspaceId:guid}/transfer-ownership")]
    public async Task<ActionResult<ApiResponse<object>>> TransferOwnership(Guid workspaceId, [FromBody] TransferOwnershipRequest req, CancellationToken ct)
    {
        await _workspaceService.TransferOwnershipAsync(_currentUser.RequiredUserId, workspaceId, req, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã chuyển nhượng quyền Chủ sở hữu Workspace." }));
    }

    [HttpDelete("{workspaceId:guid}")]
    public async Task<ActionResult<ApiResponse<object>>> Delete(Guid workspaceId, CancellationToken ct)
    {
        await _workspaceService.DeleteWorkspaceAsync(_currentUser.RequiredUserId, workspaceId, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã xóa Workspace." }));
    }

    [HttpGet("{workspaceId:guid}/members")]
    public async Task<ActionResult<ApiResponse<List<WorkspaceMemberDto>>>> GetMembers(Guid workspaceId, CancellationToken ct)
    {
        var result = await _workspaceService.GetMembersAsync(_currentUser.RequiredUserId, workspaceId, ct);
        return Ok(ApiResponse<List<WorkspaceMemberDto>>.Ok(result));
    }

    /// <summary>[UC-09 | WS:Admin+] Đổi vai trò thành viên Workspace (chặn hạ quyền Owner cuối — BR-01)</summary>
    [HttpPatch("{workspaceId:guid}/members/{userId:guid}/role")]
    public async Task<ActionResult<ApiResponse<WorkspaceMemberDto>>> UpdateMemberRole(
        Guid workspaceId, Guid userId, [FromBody] UpdateWorkspaceMemberRoleRequest req, CancellationToken ct)
    {
        var result = await _workspaceService.UpdateMemberRoleAsync(_currentUser.RequiredUserId, workspaceId, userId, req, ct);
        return Ok(ApiResponse<WorkspaceMemberDto>.Ok(result));
    }

    /// <summary>[UC-09 | WS:Admin+] Gỡ thành viên khỏi Workspace (Task chưa Done chuyển sang Unassigned — BR-10)</summary>
    [HttpDelete("{workspaceId:guid}/members/{userId:guid}")]
    public async Task<ActionResult<ApiResponse<object>>> RemoveMember(Guid workspaceId, Guid userId, CancellationToken ct)
    {
        await _workspaceService.RemoveMemberAsync(_currentUser.RequiredUserId, workspaceId, userId, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã gỡ thành viên khỏi Workspace." }));
    }

    /// <summary>[UC-09 | WS:Admin+] Gửi lời mời cho tài khoản đã đăng ký (hạn 7 ngày, dùng 1 lần — BR-12)</summary>
    [HttpPost("{workspaceId:guid}/invitations")]
    [ProducesResponseType(typeof(ApiResponse<InvitationDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<InvitationDto>>> CreateInvitation(
        Guid workspaceId, [FromBody] CreateInvitationRequest req, CancellationToken ct)
    {
        var result = await _invitationService.CreateInvitationAsync(_currentUser.RequiredUserId, workspaceId, req, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<InvitationDto>.Ok(result));
    }

    [HttpGet("{workspaceId:guid}/invitations")]
    public async Task<ActionResult<ApiResponse<List<InvitationDto>>>> GetInvitations(Guid workspaceId, CancellationToken ct)
    {
        var result = await _invitationService.GetWorkspaceInvitationsAsync(_currentUser.RequiredUserId, workspaceId, ct);
        return Ok(ApiResponse<List<InvitationDto>>.Ok(result));
    }

    [HttpDelete("{workspaceId:guid}/invitations/{invitationId:guid}")]
    public async Task<ActionResult<ApiResponse<object>>> RevokeInvitation(Guid workspaceId, Guid invitationId, CancellationToken ct)
    {
        await _invitationService.RevokeInvitationAsync(_currentUser.RequiredUserId, workspaceId, invitationId, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã thu hồi lời mời." }));
    }
}
