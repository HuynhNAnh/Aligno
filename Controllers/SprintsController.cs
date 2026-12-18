using Aligno.Application.Common;
using Aligno.Application.DTOs.Sprints;
using Aligno.Application.Interfaces;
using Aligno.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aligno.Controllers;

[ApiController]
[Authorize]
[Route("api/v1")]
public class SprintsController : ControllerBase
{
    private readonly SprintService _sprintService;
    private readonly ICurrentUserService _currentUser;

    public SprintsController(SprintService sprintService, ICurrentUserService currentUser)
    {
        _sprintService = sprintService;
        _currentUser = currentUser;
    }

    [HttpGet("projects/{projectId:guid}/backlog")]
    public async Task<ActionResult<ApiResponse<BacklogResponseDto>>> GetBacklog(Guid projectId, CancellationToken ct)
    {
        var result = await _sprintService.GetBacklogAsync(_currentUser.RequiredUserId, projectId, ct);
        return Ok(ApiResponse<BacklogResponseDto>.Ok(result));
    }

    [HttpPatch("projects/{projectId:guid}/backlog/reorder")]
    public async Task<ActionResult<ApiResponse<object>>> ReorderBacklog(Guid projectId, [FromBody] ReorderBacklogRequest req, CancellationToken ct)
    {
        var newRank = await _sprintService.ReorderBacklogAsync(_currentUser.RequiredUserId, projectId, req, ct);
        return Ok(ApiResponse<object>.Ok(new { req.TaskId, newBacklogRank = newRank }));
    }

    [HttpGet("projects/{projectId:guid}/sprints")]
    public async Task<ActionResult<ApiResponse<List<SprintDto>>>> GetSprints(Guid projectId, CancellationToken ct)
    {
        var result = await _sprintService.GetSprintsAsync(_currentUser.RequiredUserId, projectId, ct);
        return Ok(ApiResponse<List<SprintDto>>.Ok(result));
    }

    [HttpPost("projects/{projectId:guid}/sprints")]
    public async Task<ActionResult<ApiResponse<SprintDto>>> CreateSprint(Guid projectId, [FromBody] CreateSprintRequest req, CancellationToken ct)
    {
        var result = await _sprintService.CreateSprintAsync(_currentUser.RequiredUserId, projectId, req, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<SprintDto>.Ok(result));
    }

    [HttpPut("sprints/{sprintId:guid}")]
    public async Task<ActionResult<ApiResponse<SprintDto>>> UpdateSprint(Guid sprintId, [FromBody] UpdateSprintRequest req, CancellationToken ct)
    {
        var result = await _sprintService.UpdateSprintAsync(_currentUser.RequiredUserId, sprintId, req, ct);
        return Ok(ApiResponse<SprintDto>.Ok(result));
    }

    [HttpDelete("sprints/{sprintId:guid}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteSprint(Guid sprintId, CancellationToken ct)
    {
        await _sprintService.DeleteSprintAsync(_currentUser.RequiredUserId, sprintId, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã xóa Sprint và đẩy các công việc về Backlog." }));
    }

    [HttpPost("sprints/{sprintId:guid}/tasks")]
    public async Task<ActionResult<ApiResponse<object>>> AddTasks(Guid sprintId, [FromBody] AddTasksToSprintRequest req, CancellationToken ct)
    {
        await _sprintService.AddTasksToSprintAsync(_currentUser.RequiredUserId, sprintId, req, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã đưa công việc vào Sprint." }));
    }

    [HttpDelete("sprints/{sprintId:guid}/tasks/{taskId:guid}")]
    public async Task<ActionResult<ApiResponse<object>>> RemoveTask(Guid sprintId, Guid taskId, CancellationToken ct)
    {
        await _sprintService.RemoveTaskFromSprintAsync(_currentUser.RequiredUserId, sprintId, taskId, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã rút công việc khỏi Sprint về Backlog." }));
    }

    [HttpPost("sprints/{sprintId:guid}/start")]
    public async Task<ActionResult<ApiResponse<SprintDto>>> StartSprint(Guid sprintId, CancellationToken ct)
    {
        var result = await _sprintService.StartSprintAsync(_currentUser.RequiredUserId, sprintId, ct);
        return Ok(ApiResponse<SprintDto>.Ok(result));
    }

    [HttpGet("sprints/{sprintId:guid}/completion-preview")]
    public async Task<ActionResult<ApiResponse<SprintCompletionPreviewDto>>> CompletionPreview(Guid sprintId, CancellationToken ct)
    {
        var result = await _sprintService.GetCompletionPreviewAsync(_currentUser.RequiredUserId, sprintId, ct);
        return Ok(ApiResponse<SprintCompletionPreviewDto>.Ok(result));
    }

    [HttpPost("sprints/{sprintId:guid}/complete")]
    public async Task<ActionResult<ApiResponse<CompleteSprintResultDto>>> CompleteSprint(
        Guid sprintId, [FromBody] CompleteSprintRequest? req, CancellationToken ct)
    {
        var result = await _sprintService.CompleteSprintAsync(_currentUser.RequiredUserId, sprintId, req ?? new CompleteSprintRequest(), ct);
        return Ok(ApiResponse<CompleteSprintResultDto>.Ok(result));
    }
}
