using Aligno.Application.Common;
using Aligno.Application.DTOs.Admin;
using Aligno.Application.Interfaces;
using Aligno.Domain.Enums;
using Aligno.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Aligno.Controllers;

/// <summary>Nhóm 10: Quản trị Hệ thống — Dashboard, Quản lý User &amp; Quyền Admin, Quản lý Teams/Workspaces &amp; Audit Logs (UC-40..UC-43)</summary>
[ApiController]
[Authorize]
[Route("api/v1/admin")]
public class AdminController : ControllerBase
{
    private readonly AdminService _adminService;
    private readonly ICurrentUserService _currentUser;

    public AdminController(AdminService adminService, ICurrentUserService currentUser)
    {
        _adminService = adminService;
        _currentUser = currentUser;
    }

    /// <summary>[UC-41 | SysAdmin] Thống kê tổng quan toàn hệ thống (Users, Workspaces, Projects, Realtime, Storage, Tăng trưởng 7 ngày)</summary>
    [HttpGet("dashboard")]
    public async Task<ActionResult<ApiResponse<AdminDashboardDto>>> GetDashboard(CancellationToken ct)
    {
        var result = await _adminService.GetDashboardAsync(_currentUser.RequiredUserId, ct);
        return Ok(ApiResponse<AdminDashboardDto>.Ok(result));
    }

    /// <summary>[UC-40 | SysAdmin] Tìm kiếm, lọc và phân trang tài khoản người dùng toàn hệ thống</summary>
    [HttpGet("users")]
    public async Task<ActionResult<ApiResponse<List<AdminUserDto>>>> GetUsers(
        [FromQuery] string? search,
        [FromQuery] UserStatus? status,
        [FromQuery] SystemRole? role,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var paged = await _adminService.GetUsersAsync(_currentUser.RequiredUserId, search, status, role, page, pageSize, ct);
        return Ok(ApiResponse<List<AdminUserDto>>.Ok(paged.Items, paged.Meta));
    }

    /// <summary>[UC-40 | SysAdmin] Xem chi tiết người dùng, phiên đăng nhập và danh sách Team tham gia</summary>
    [HttpGet("users/{userId:guid}")]
    public async Task<ActionResult<ApiResponse<AdminUserDetailDto>>> GetUserDetail(Guid userId, CancellationToken ct)
    {
        var result = await _adminService.GetUserDetailAsync(_currentUser.RequiredUserId, userId, ct);
        return Ok(ApiResponse<AdminUserDetailDto>.Ok(result));
    }

    /// <summary>[UC-40 | SysAdmin] Khóa (Suspended) hoặc Mở khóa/Kích hoạt (Active) người dùng; tự thu hồi RefreshToken &amp; đẩy SignalR ForceLogout</summary>
    [HttpPatch("users/{userId:guid}/status")]
    public async Task<ActionResult<ApiResponse<AdminUserDto>>> UpdateUserStatus(
        Guid userId, [FromBody] UpdateUserStatusRequest req, CancellationToken ct)
    {
        var result = await _adminService.UpdateUserStatusAsync(_currentUser.RequiredUserId, userId, req, ct);
        return Ok(ApiResponse<AdminUserDto>.Ok(result));
    }

    /// <summary>[UC-40 | SysAdmin] Nâng quyền hoặc hạ quyền SystemAdmin (bảo vệ Admin hoạt động cuối cùng — BR-ADMIN-01)</summary>
    [HttpPatch("users/{userId:guid}/role")]
    public async Task<ActionResult<ApiResponse<AdminUserDto>>> UpdateUserRole(
        Guid userId, [FromBody] UpdateUserRoleRequest req, CancellationToken ct)
    {
        var result = await _adminService.UpdateUserRoleAsync(_currentUser.RequiredUserId, userId, req, ct);
        return Ok(ApiResponse<AdminUserDto>.Ok(result));
    }

    /// <summary>[UC-43 | SysAdmin] Danh sách toàn bộ Teams / Workspaces trên hệ thống (lọc Active / Đã xóa mềm)</summary>
    [HttpGet("workspaces")]
    public async Task<ActionResult<ApiResponse<List<AdminWorkspaceDto>>>> GetWorkspaces(
        [FromQuery] string? search,
        [FromQuery] string? status = "all",
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var paged = await _adminService.GetWorkspacesAsync(_currentUser.RequiredUserId, search, status, page, pageSize, ct);
        return Ok(ApiResponse<List<AdminWorkspaceDto>>.Ok(paged.Items, paged.Meta));
    }

    /// <summary>[UC-43 | SysAdmin] Xem chi tiết 1 Workspace gồm danh sách thành viên và các dự án bên trong</summary>
    [HttpGet("workspaces/{workspaceId:guid}")]
    public async Task<ActionResult<ApiResponse<AdminWorkspaceDetailDto>>> GetWorkspaceDetail(Guid workspaceId, CancellationToken ct)
    {
        var result = await _adminService.GetWorkspaceDetailAsync(_currentUser.RequiredUserId, workspaceId, ct);
        return Ok(ApiResponse<AdminWorkspaceDetailDto>.Ok(result));
    }

    /// <summary>[UC-43 | SysAdmin] Chuyển quyền Chủ sở hữu (Workspace Owner) khẩn cấp</summary>
    [HttpPost("workspaces/{workspaceId:guid}/transfer-ownership")]
    public async Task<ActionResult<ApiResponse<AdminWorkspaceDetailDto>>> TransferWorkspaceOwnership(
        Guid workspaceId, [FromBody] AdminTransferWorkspaceOwnerRequest req, CancellationToken ct)
    {
        var result = await _adminService.TransferWorkspaceOwnershipAsync(_currentUser.RequiredUserId, workspaceId, req, ct);
        return Ok(ApiResponse<AdminWorkspaceDetailDto>.Ok(result));
    }

    /// <summary>[UC-43 | SysAdmin] Xóa mềm Workspace</summary>
    [HttpDelete("workspaces/{workspaceId:guid}")]
    public async Task<ActionResult<ApiResponse<object>>> SoftDeleteWorkspace(
        Guid workspaceId, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] AdminDeleteWorkspaceRequest? req = null, CancellationToken ct = default)
    {
        await _adminService.SoftDeleteWorkspaceAsync(_currentUser.RequiredUserId, workspaceId, req, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã xóa mềm Workspace thành công." }));
    }

    /// <summary>[UC-43 | SysAdmin] Khôi phục Workspace đã xóa mềm</summary>
    [HttpPost("workspaces/{workspaceId:guid}/restore")]
    public async Task<ActionResult<ApiResponse<object>>> RestoreWorkspace(Guid workspaceId, CancellationToken ct)
    {
        await _adminService.RestoreWorkspaceAsync(_currentUser.RequiredUserId, workspaceId, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã khôi phục Workspace thành công." }));
    }

    /// <summary>[UC-42 | SysAdmin] Tra cứu Nhật ký Bảo mật &amp; Quản trị Hệ thống (SystemAuditLogs)</summary>
    [HttpGet("audit-logs")]
    public async Task<ActionResult<ApiResponse<List<SystemAuditLogDto>>>> GetAuditLogs(
        [FromQuery] string? action,
        [FromQuery] Guid? actorId,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 30,
        CancellationToken ct = default)
    {
        var paged = await _adminService.GetAuditLogsAsync(_currentUser.RequiredUserId, action, actorId, from, to, page, pageSize, ct);
        return Ok(ApiResponse<List<SystemAuditLogDto>>.Ok(paged.Items, paged.Meta));
    }
}
