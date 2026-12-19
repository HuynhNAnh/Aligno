using Aligno.Application.Common;
using Aligno.Application.DTOs.Projects;
using Aligno.Application.Interfaces;
using Aligno.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aligno.Presentation.Controllers;

/// <summary>Nhóm 3: Dự án, Thành viên Dự án RBAC, Cột Kanban/WIP &amp; Nhãn (UC-11..UC-15, UC-21, UC-27, BR-09, BR-14)</summary>
[ApiController]
[Authorize]
[Route("api/v1")]
public class ProjectsController : ControllerBase
{
    private readonly ProjectService _projectService;
    private readonly ICurrentUserService _currentUser;

    public ProjectsController(ProjectService projectService, ICurrentUserService currentUser)
    {
        _projectService = projectService;
        _currentUser = currentUser;
    }

    [HttpGet("workspaces/{workspaceId:guid}/projects")]
    public async Task<ActionResult<ApiResponse<List<ProjectDto>>>> GetByWorkspace(Guid workspaceId, CancellationToken ct)
    {
        var result = await _projectService.GetWorkspaceProjectsAsync(_currentUser.RequiredUserId, workspaceId, ct);
        return Ok(ApiResponse<List<ProjectDto>>.Ok(result));
    }

    /// <summary>[UC-11 | WS:Admin+] Tạo dự án mới kèm 4 cột Kanban chuẩn (To Do, In Progress, In Review, Done)</summary>
    [HttpPost("workspaces/{workspaceId:guid}/projects")]
    public async Task<ActionResult<ApiResponse<ProjectDto>>> Create(Guid workspaceId, [FromBody] CreateProjectRequest req, CancellationToken ct)
    {
        var result = await _projectService.CreateProjectAsync(_currentUser.RequiredUserId, workspaceId, req, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<ProjectDto>.Ok(result));
    }

    [HttpGet("projects/{projectId:guid}")]
    public async Task<ActionResult<ApiResponse<ProjectDto>>> GetDetail(Guid projectId, CancellationToken ct)
    {
        var result = await _projectService.GetProjectDetailAsync(_currentUser.RequiredUserId, projectId, ct);
        return Ok(ApiResponse<ProjectDto>.Ok(result));
    }

    [HttpPut("projects/{projectId:guid}")]
    public async Task<ActionResult<ApiResponse<ProjectDto>>> Update(Guid projectId, [FromBody] UpdateProjectRequest req, CancellationToken ct)
    {
        var result = await _projectService.UpdateProjectAsync(_currentUser.RequiredUserId, projectId, req, ct);
        return Ok(ApiResponse<ProjectDto>.Ok(result));
    }

    /// <summary>Thay đổi ảnh nền bảng dùng chung; gửi null để khôi phục nền mặc định.</summary>
    [HttpPut("projects/{projectId:guid}/board/background")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<object>>> UpdateBoardBackground(
        Guid projectId, [FromBody] UpdateBoardBackgroundRequest req, CancellationToken ct)
    {
        var imageUrl = await _projectService.UpdateBoardBackgroundAsync(_currentUser.RequiredUserId, projectId, req.BackgroundImageUrl, ct);
        return Ok(ApiResponse<object>.Ok(new { backgroundImageUrl = imageUrl }));
    }

    /// <summary>[UC-13 | PRJ:PM+] Lưu trữ dự án sang chế độ Chỉ đọc (Archived — BR-14)</summary>
    [HttpPost("projects/{projectId:guid}/archive")]
    public async Task<ActionResult<ApiResponse<ProjectDto>>> Archive(Guid projectId, CancellationToken ct)
    {
        var result = await _projectService.ArchiveProjectAsync(_currentUser.RequiredUserId, projectId, ct);
        return Ok(ApiResponse<ProjectDto>.Ok(result));
    }

    /// <summary>[UC-13 | PRJ:PM+] Khôi phục dự án từ Archived về Active</summary>
    [HttpPost("projects/{projectId:guid}/restore")]
    public async Task<ActionResult<ApiResponse<ProjectDto>>> Restore(Guid projectId, CancellationToken ct)
    {
        var result = await _projectService.RestoreProjectAsync(_currentUser.RequiredUserId, projectId, ct);
        return Ok(ApiResponse<ProjectDto>.Ok(result));
    }

    [HttpDelete("projects/{projectId:guid}")]
    public async Task<ActionResult<ApiResponse<object>>> Delete(Guid projectId, CancellationToken ct)
    {
        await _projectService.DeleteProjectAsync(_currentUser.RequiredUserId, projectId, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã xóa mềm dự án." }));
    }

    // --- Members ---

    [HttpGet("projects/{projectId:guid}/members")]
    public async Task<ActionResult<ApiResponse<List<ProjectMemberDto>>>> GetMembers(Guid projectId, CancellationToken ct)
    {
        var result = await _projectService.GetMembersAsync(_currentUser.RequiredUserId, projectId, ct);
        return Ok(ApiResponse<List<ProjectMemberDto>>.Ok(result));
    }

    /// <summary>[UC-15 | PRJ:PM+] Thêm thành viên Workspace vào dự án kèm vai trò (PM/TeamMember/Viewer — BR-02)</summary>
    [HttpPost("projects/{projectId:guid}/members")]
    public async Task<ActionResult<ApiResponse<ProjectMemberDto>>> AddMember(Guid projectId, [FromBody] AddProjectMemberRequest req, CancellationToken ct)
    {
        var result = await _projectService.AddMemberAsync(_currentUser.RequiredUserId, projectId, req, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<ProjectMemberDto>.Ok(result));
    }

    [HttpPatch("projects/{projectId:guid}/members/{userId:guid}")]
    public async Task<ActionResult<ApiResponse<ProjectMemberDto>>> UpdateMemberRole(
        Guid projectId, Guid userId, [FromBody] UpdateProjectMemberRoleRequest req, CancellationToken ct)
    {
        var result = await _projectService.UpdateMemberRoleAsync(_currentUser.RequiredUserId, projectId, userId, req, ct);
        return Ok(ApiResponse<ProjectMemberDto>.Ok(result));
    }

    [HttpDelete("projects/{projectId:guid}/members/{userId:guid}")]
    public async Task<ActionResult<ApiResponse<object>>> RemoveMember(Guid projectId, Guid userId, CancellationToken ct)
    {
        await _projectService.RemoveMemberAsync(_currentUser.RequiredUserId, projectId, userId, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã gỡ thành viên khỏi dự án." }));
    }

    // --- Board Columns ---

    [HttpGet("projects/{projectId:guid}/columns")]
    public async Task<ActionResult<ApiResponse<List<BoardColumnDto>>>> GetColumns(Guid projectId, CancellationToken ct)
    {
        var result = await _projectService.GetColumnsAsync(_currentUser.RequiredUserId, projectId, ct);
        return Ok(ApiResponse<List<BoardColumnDto>>.Ok(result));
    }

    [HttpPost("projects/{projectId:guid}/columns")]
    public async Task<ActionResult<ApiResponse<BoardColumnDto>>> CreateColumn(Guid projectId, [FromBody] CreateBoardColumnRequest req, CancellationToken ct)
    {
        var result = await _projectService.CreateColumnAsync(_currentUser.RequiredUserId, projectId, req, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<BoardColumnDto>.Ok(result));
    }

    [HttpPut("projects/{projectId:guid}/columns/{columnId:guid}")]
    public async Task<ActionResult<ApiResponse<BoardColumnDto>>> UpdateColumn(
        Guid projectId, Guid columnId, [FromBody] UpdateBoardColumnRequest req, CancellationToken ct)
    {
        var result = await _projectService.UpdateColumnAsync(_currentUser.RequiredUserId, projectId, columnId, req, ct);
        return Ok(ApiResponse<BoardColumnDto>.Ok(result));
    }

    [HttpPatch("projects/{projectId:guid}/columns/reorder")]
    public async Task<ActionResult<ApiResponse<List<BoardColumnDto>>>> ReorderColumns(
        Guid projectId, [FromBody] ReorderColumnsRequest req, CancellationToken ct)
    {
        var result = await _projectService.ReorderColumnsAsync(_currentUser.RequiredUserId, projectId, req, ct);
        return Ok(ApiResponse<List<BoardColumnDto>>.Ok(result));
    }

    /// <summary>[UC-21 | PRJ:PM+] Xóa cột tùy chỉnh &amp; chuyển Task sang cột đích (bảo vệ cột In Review/Done — BR-09)</summary>
    [HttpDelete("projects/{projectId:guid}/columns/{columnId:guid}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteColumn(
        Guid projectId, Guid columnId, [FromQuery] Guid? targetColumnId, CancellationToken ct)
    {
        await _projectService.DeleteColumnAsync(_currentUser.RequiredUserId, projectId, columnId, targetColumnId, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã xóa cột Kanban." }));
    }

    // --- Labels ---

    [HttpGet("projects/{projectId:guid}/labels")]
    public async Task<ActionResult<ApiResponse<List<LabelDto>>>> GetLabels(Guid projectId, CancellationToken ct)
    {
        var result = await _projectService.GetLabelsAsync(_currentUser.RequiredUserId, projectId, ct);
        return Ok(ApiResponse<List<LabelDto>>.Ok(result));
    }

    [HttpPost("projects/{projectId:guid}/labels")]
    public async Task<ActionResult<ApiResponse<LabelDto>>> CreateLabel(Guid projectId, [FromBody] CreateLabelRequest req, CancellationToken ct)
    {
        var result = await _projectService.CreateLabelAsync(_currentUser.RequiredUserId, projectId, req, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<LabelDto>.Ok(result));
    }

    [HttpPut("projects/{projectId:guid}/labels/{labelId:guid}")]
    public async Task<ActionResult<ApiResponse<LabelDto>>> UpdateLabel(
        Guid projectId, Guid labelId, [FromBody] UpdateLabelRequest req, CancellationToken ct)
    {
        var result = await _projectService.UpdateLabelAsync(_currentUser.RequiredUserId, projectId, labelId, req, ct);
        return Ok(ApiResponse<LabelDto>.Ok(result));
    }

    [HttpDelete("projects/{projectId:guid}/labels/{labelId:guid}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteLabel(Guid projectId, Guid labelId, CancellationToken ct)
    {
        await _projectService.DeleteLabelAsync(_currentUser.RequiredUserId, projectId, labelId, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã xóa nhãn." }));
    }
}
