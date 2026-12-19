using Aligno.Application.Common;
using Aligno.Application.DTOs.Admin;
using Aligno.Application.DTOs.Ml;
using Aligno.Application.Interfaces;
using Aligno.Domain.Enums;
using Aligno.Infrastructure.Ml;
using Aligno.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Aligno.Presentation.Controllers;

/// <summary>Nhóm 10: Quản trị Hệ thống — Dashboard, Quản lý User &amp; Quyền Admin, Quản lý Teams/Workspaces &amp; Audit Logs (UC-40..UC-43)</summary>
[ApiController]
[Authorize]
[Route("api/v1/admin")]
public class AdminController : ControllerBase
{
    private readonly AdminService _adminService;
    private readonly MlPredictionService _mlService;
    private readonly ICurrentUserService _currentUser;

    public AdminController(AdminService adminService, MlPredictionService mlService, ICurrentUserService currentUser)
    {
        _adminService = adminService;
        _mlService = mlService;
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

    /// <summary>[UC-45 | SysAdmin] Tạo tài khoản người dùng mới trực tiếp (tự kích hoạt Active)</summary>
    [HttpPost("users")]
    public async Task<ActionResult<ApiResponse<AdminUserDto>>> CreateUser(
        [FromBody] AdminCreateUserRequest req, CancellationToken ct)
    {
        var result = await _adminService.CreateUserAsync(_currentUser.RequiredUserId, req, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<AdminUserDto>.Ok(result));
    }

    /// <summary>[UC-45 | SysAdmin] Đặt lại mật khẩu khẩn cấp + thu hồi toàn bộ phiên đăng nhập &amp; ForceLogout</summary>
    [HttpPost("users/{userId:guid}/reset-password")]
    public async Task<ActionResult<ApiResponse<object>>> ResetUserPassword(
        Guid userId, [FromBody] AdminResetPasswordRequest req, CancellationToken ct)
    {
        await _adminService.ResetUserPasswordAsync(_currentUser.RequiredUserId, userId, req, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã đặt lại mật khẩu và yêu cầu người dùng đăng nhập lại." }));
    }

    /// <summary>[UC-45 | SysAdmin] Đăng xuất toàn bộ phiên (Force Logout) mà vẫn giữ tài khoản Active</summary>
    [HttpPost("users/{userId:guid}/force-logout")]
    public async Task<ActionResult<ApiResponse<object>>> ForceLogoutUser(
        Guid userId, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] AdminForceLogoutRequest? req = null, CancellationToken ct = default)
    {
        var revoked = await _adminService.ForceLogoutUserAsync(_currentUser.RequiredUserId, userId, req, ct);
        return Ok(ApiResponse<object>.Ok(new { revokedSessions = revoked, message = "Đã thu hồi toàn bộ phiên đăng nhập của người dùng." }));
    }

    /// <summary>[UC-47 | SysAdmin] Xuất danh sách tài khoản người dùng ra Excel (.xlsx) hoặc CSV (.csv)</summary>
    [HttpGet("users/export")]
    public async Task<IActionResult> ExportUsers(
        [FromQuery] string format = "xlsx",
        [FromQuery] string? search = null,
        [FromQuery] UserStatus? status = null,
        [FromQuery] SystemRole? role = null,
        CancellationToken ct = default)
    {
        var file = await _adminService.ExportUsersAsync(_currentUser.RequiredUserId, format, search, status, role, ct);
        return File(file.Content, file.ContentType, file.FileName);
    }

    /// <summary>[UC-44 | SysAdmin] Danh sách toàn bộ dự án xuyên suốt hệ thống (lọc theo Workspace &amp; trạng thái)</summary>
    [HttpGet("projects")]
    public async Task<ActionResult<ApiResponse<List<AdminProjectDto>>>> GetProjects(
        [FromQuery] string? search,
        [FromQuery] Guid? workspaceId,
        [FromQuery] string? status = "all",
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var paged = await _adminService.GetProjectsAsync(_currentUser.RequiredUserId, search, workspaceId, status, page, pageSize, ct);
        return Ok(ApiResponse<List<AdminProjectDto>>.Ok(paged.Items, paged.Meta));
    }

    /// <summary>[UC-44 | SysAdmin] Xem chi tiết 1 dự án (thành viên, phân bố công việc, dung lượng tệp đính kèm)</summary>
    [HttpGet("projects/{projectId:guid}")]
    public async Task<ActionResult<ApiResponse<AdminProjectDetailDto>>> GetProjectDetail(Guid projectId, CancellationToken ct)
    {
        var result = await _adminService.GetProjectDetailAsync(_currentUser.RequiredUserId, projectId, ct);
        return Ok(ApiResponse<AdminProjectDetailDto>.Ok(result));
    }

    /// <summary>[UC-44 | SysAdmin] Lưu trữ dự án sang chế độ Chỉ đọc (BR-14)</summary>
    [HttpPost("projects/{projectId:guid}/archive")]
    public async Task<ActionResult<ApiResponse<object>>> ArchiveProject(
        Guid projectId, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] AdminProjectActionRequest? req = null, CancellationToken ct = default)
    {
        await _adminService.ArchiveProjectAsync(_currentUser.RequiredUserId, projectId, req, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã chuyển dự án sang trạng thái Lưu trữ (Archived)." }));
    }

    /// <summary>[UC-44 | SysAdmin] Khôi phục dự án từ Archived về Active</summary>
    [HttpPost("projects/{projectId:guid}/restore")]
    public async Task<ActionResult<ApiResponse<object>>> RestoreActiveProject(Guid projectId, CancellationToken ct)
    {
        await _adminService.RestoreActiveProjectAsync(_currentUser.RequiredUserId, projectId, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã khôi phục dự án về trạng thái hoạt động (Active)." }));
    }

    /// <summary>[UC-44 | SysAdmin] Xóa mềm dự án (BR-13)</summary>
    [HttpDelete("projects/{projectId:guid}")]
    public async Task<ActionResult<ApiResponse<object>>> SoftDeleteProject(
        Guid projectId, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] AdminProjectActionRequest? req = null, CancellationToken ct = default)
    {
        await _adminService.SoftDeleteProjectAsync(_currentUser.RequiredUserId, projectId, req, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã xóa mềm dự án thành công." }));
    }

    /// <summary>[UC-44 | SysAdmin] Khôi phục dự án đã xóa mềm</summary>
    [HttpPost("projects/{projectId:guid}/undelete")]
    public async Task<ActionResult<ApiResponse<object>>> UndeleteProject(Guid projectId, CancellationToken ct)
    {
        await _adminService.UndeleteProjectAsync(_currentUser.RequiredUserId, projectId, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã khôi phục dự án bị xóa mềm." }));
    }

    /// <summary>[UC-46 | SysAdmin] Lịch sử các thông báo toàn hệ thống đã phát</summary>
    [HttpGet("announcements")]
    public async Task<ActionResult<ApiResponse<List<AdminAnnouncementHistoryItemDto>>>> GetAnnouncements(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var paged = await _adminService.GetAnnouncementsAsync(_currentUser.RequiredUserId, page, pageSize, ct);
        return Ok(ApiResponse<List<AdminAnnouncementHistoryItemDto>>.Ok(paged.Items, paged.Meta));
    }

    /// <summary>[UC-46 | SysAdmin] Gửi thông báo toàn hệ thống (System Broadcast) Realtime tới người dùng</summary>
    [HttpPost("announcements")]
    public async Task<ActionResult<ApiResponse<AdminAnnouncementResultDto>>> SendAnnouncement(
        [FromBody] AdminSendAnnouncementRequest req, CancellationToken ct)
    {
        var result = await _adminService.SendAnnouncementAsync(_currentUser.RequiredUserId, req, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<AdminAnnouncementResultDto>.Ok(result));
    }

    /// <summary>[UC-47 | SysAdmin] Xuất Nhật ký Hệ thống (SystemAuditLogs) ra Excel (.xlsx) hoặc CSV (.csv)</summary>
    [HttpGet("audit-logs/export")]
    public async Task<IActionResult> ExportAuditLogs(
        [FromQuery] string format = "xlsx",
        [FromQuery] string? action = null,
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        CancellationToken ct = default)
    {
        var file = await _adminService.ExportAuditLogsAsync(_currentUser.RequiredUserId, format, action, from, to, ct);
        return File(file.Content, file.ContentType, file.FileName);
    }

    // ==================== UC-51: System Admin MLOps Lite ====================

    /// <summary>[UC-51 | SysAdmin] Xem trạng thái &amp; chỉ số đánh giá (AUC, F1, Accuracy, MAE, RMSE, R2) của 5 mô hình ML.NET</summary>
    [HttpGet("ml/status")]
    public async Task<ActionResult<ApiResponse<MlSystemStatusDto>>> GetMlStatus(CancellationToken ct)
    {
        var result = await _mlService.GetAdminMlStatusAsync(_currentUser.RequiredUserId, ct);
        return Ok(ApiResponse<MlSystemStatusDto>.Ok(result));
    }

    /// <summary>[UC-51 | SysAdmin] Kích hoạt huấn luyện lại toàn bộ 5 mô hình ML.NET từ dữ liệu mới nhất</summary>
    [HttpPost("ml/retrain")]
    public async Task<ActionResult<ApiResponse<MlSystemStatusDto>>> RetrainMlModels(CancellationToken ct)
    {
        var result = await _mlService.TriggerRetrainAsync(_currentUser.RequiredUserId, "ManualAdmin", ct);
        return Ok(ApiResponse<MlSystemStatusDto>.Ok(result));
    }

    /// <summary>[UC-51 | SysAdmin] Bật/tắt tính năng Machine Learning toàn hệ thống &amp; chỉnh chu kỳ tự động huấn luyện lại</summary>
    [HttpPatch("ml/config")]
    public async Task<ActionResult<ApiResponse<MlSystemStatusDto>>> UpdateMlConfig(
        [FromBody] MlConfigUpdateRequest req, CancellationToken ct)
    {
        var result = await _mlService.UpdateMlConfigAsync(_currentUser.RequiredUserId, req, ct);
        return Ok(ApiResponse<MlSystemStatusDto>.Ok(result));
    }

    /// <summary>[UC-51 | SysAdmin] Xem lịch sử các đợt huấn luyện mô hình ML.NET &amp; diễn tiến chỉ số đánh giá</summary>
    [HttpGet("ml/history")]
    public async Task<ActionResult<ApiResponse<List<MlTrainingHistoryItemDto>>>> GetMlHistory(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 15,
        CancellationToken ct = default)
    {
        var paged = await _mlService.GetTrainingHistoryAsync(_currentUser.RequiredUserId, page, pageSize, ct);
        return Ok(ApiResponse<List<MlTrainingHistoryItemDto>>.Ok(paged.Items, paged.Meta));
    }

    /// <summary>[UC-51 | SysAdmin] Kiểm thử suy luận nhanh (ML Playground) cho Loại task, Ưu tiên &amp; Ước lượng giờ</summary>
    [HttpPost("ml/playground")]
    public async Task<ActionResult<ApiResponse<TaskSuggestionDto>>> RunMlPlayground(
        [FromBody] TaskSuggestionRequest req, CancellationToken ct)
    {
        var result = await _mlService.RunAdminPlaygroundAsync(_currentUser.RequiredUserId, req, ct);
        return Ok(ApiResponse<TaskSuggestionDto>.Ok(result));
    }
}
