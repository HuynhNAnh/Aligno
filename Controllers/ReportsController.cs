using Aligno.Application.Common;
using Aligno.Application.DTOs.Reports;
using Aligno.Application.Interfaces;
using Aligno.Domain.Enums;
using Aligno.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aligno.Controllers;

[ApiController]
[Authorize]
[Route("api/v1")]
public class ReportsController : ControllerBase
{
    private readonly ReportService _reportService;
    private readonly ICurrentUserService _currentUser;

    public ReportsController(ReportService reportService, ICurrentUserService currentUser)
    {
        _reportService = reportService;
        _currentUser = currentUser;
    }

    [HttpGet("me/tasks")]
    public async Task<ActionResult<ApiResponse<List<MyTaskItemDto>>>> GetMyTasks(
        [FromQuery] WorkTaskStatus? status,
        [FromQuery] TaskPriority? priority,
        [FromQuery] bool? overdueOnly,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var paged = await _reportService.GetMyTasksAsync(
            _currentUser.RequiredUserId, status, priority, overdueOnly, search, page, pageSize, ct);
        return Ok(ApiResponse<List<MyTaskItemDto>>.Ok(paged.Items, paged.Meta));
    }

    [HttpGet("workspaces/{workspaceId:guid}/search")]
    public async Task<ActionResult<ApiResponse<WorkspaceSearchResultDto>>> SearchWorkspace(
        Guid workspaceId, [FromQuery] string? q, CancellationToken ct)
    {
        var result = await _reportService.SearchWorkspaceAsync(_currentUser.RequiredUserId, workspaceId, q, ct);
        return Ok(ApiResponse<WorkspaceSearchResultDto>.Ok(result));
    }

    [HttpGet("projects/{projectId:guid}/reports/overview")]
    public async Task<ActionResult<ApiResponse<ProjectOverviewReportDto>>> GetOverview(Guid projectId, CancellationToken ct)
    {
        var result = await _reportService.GetProjectOverviewAsync(_currentUser.RequiredUserId, projectId, ct);
        return Ok(ApiResponse<ProjectOverviewReportDto>.Ok(result));
    }

    [HttpGet("projects/{projectId:guid}/reports/burndown")]
    public async Task<ActionResult<ApiResponse<BurndownReportDto>>> GetBurndown(
        Guid projectId, [FromQuery] Guid? sprintId, CancellationToken ct)
    {
        var result = await _reportService.GetBurndownAsync(_currentUser.RequiredUserId, projectId, sprintId, ct);
        return Ok(ApiResponse<BurndownReportDto>.Ok(result));
    }

    [HttpGet("projects/{projectId:guid}/reports/velocity")]
    public async Task<ActionResult<ApiResponse<VelocityReportDto>>> GetVelocity(Guid projectId, CancellationToken ct)
    {
        var result = await _reportService.GetVelocityAsync(_currentUser.RequiredUserId, projectId, ct);
        return Ok(ApiResponse<VelocityReportDto>.Ok(result));
    }

    [HttpGet("projects/{projectId:guid}/reports/workload")]
    public async Task<ActionResult<ApiResponse<WorkloadReportDto>>> GetWorkload(Guid projectId, CancellationToken ct)
    {
        var result = await _reportService.GetWorkloadAsync(_currentUser.RequiredUserId, projectId, ct);
        return Ok(ApiResponse<WorkloadReportDto>.Ok(result));
    }

    [HttpGet("projects/{projectId:guid}/reports/export")]
    public async Task<IActionResult> ExportReport(
        Guid projectId, [FromQuery] string format = "xlsx", CancellationToken ct = default)
    {
        var exported = await _reportService.ExportProjectReportAsync(_currentUser.RequiredUserId, projectId, format, ct);
        return File(exported.Content, exported.ContentType, exported.FileName);
    }
}
