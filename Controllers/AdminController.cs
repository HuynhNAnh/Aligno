using Aligno.Application.Common;
using Aligno.Application.DTOs.Admin;
using Aligno.Application.Interfaces;
using Aligno.Domain.Enums;
using Aligno.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aligno.Controllers;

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

    [HttpGet("dashboard")]
    public async Task<ActionResult<ApiResponse<AdminDashboardDto>>> GetDashboard(CancellationToken ct)
    {
        var result = await _adminService.GetDashboardAsync(_currentUser.RequiredUserId, ct);
        return Ok(ApiResponse<AdminDashboardDto>.Ok(result));
    }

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

    [HttpPatch("users/{userId:guid}/status")]
    public async Task<ActionResult<ApiResponse<AdminUserDto>>> UpdateUserStatus(
        Guid userId, [FromBody] UpdateUserStatusRequest req, CancellationToken ct)
    {
        var result = await _adminService.UpdateUserStatusAsync(_currentUser.RequiredUserId, userId, req, ct);
        return Ok(ApiResponse<AdminUserDto>.Ok(result));
    }

    [HttpGet("workspaces")]
    public async Task<ActionResult<ApiResponse<List<AdminWorkspaceDto>>>> GetWorkspaces(
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var paged = await _adminService.GetWorkspacesAsync(_currentUser.RequiredUserId, search, page, pageSize, ct);
        return Ok(ApiResponse<List<AdminWorkspaceDto>>.Ok(paged.Items, paged.Meta));
    }

    [HttpGet("audit-logs")]
    public async Task<ActionResult<ApiResponse<List<SystemAuditLogDto>>>> GetAuditLogs(
        [FromQuery] string? action,
        [FromQuery] Guid? actorId,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var paged = await _adminService.GetAuditLogsAsync(_currentUser.RequiredUserId, action, actorId, from, to, page, pageSize, ct);
        return Ok(ApiResponse<List<SystemAuditLogDto>>.Ok(paged.Items, paged.Meta));
    }
}
