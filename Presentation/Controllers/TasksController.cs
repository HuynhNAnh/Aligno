using Aligno.Application.Common;
using Aligno.Application.DTOs.Tasks;
using Aligno.Application.Interfaces;
using Aligno.Domain.Enums;
using Aligno.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aligno.Presentation.Controllers;

/// <summary>Nhóm 5: Kanban Board, Công việc, Cổng Kiểm duyệt Bắt buộc PM, Subtasks &amp; Dependencies (UC-22..UC-27, BR-04, BR-08)</summary>
[ApiController]
[Authorize]
[Route("api/v1")]
public class TasksController : ControllerBase
{
    private readonly TaskService _taskService;
    private readonly ICurrentUserService _currentUser;

    public TasksController(TaskService taskService, ICurrentUserService currentUser)
    {
        _taskService = taskService;
        _currentUser = currentUser;
    }

    [HttpGet("projects/{projectId:guid}/board")]
    public async Task<ActionResult<ApiResponse<KanbanBoardDto>>> GetBoard(
        Guid projectId,
        [FromQuery] Guid? assigneeId,
        [FromQuery] TaskPriority? priority,
        [FromQuery] TaskType? taskType,
        [FromQuery] Guid? labelId,
        [FromQuery] string? search,
        CancellationToken ct)
    {
        var result = await _taskService.GetKanbanBoardAsync(
            _currentUser.RequiredUserId, projectId, assigneeId, priority, taskType, labelId, search, ct);
        return Ok(ApiResponse<KanbanBoardDto>.Ok(result));
    }

    [HttpGet("projects/{projectId:guid}/tasks")]
    public async Task<ActionResult<ApiResponse<List<TaskSummaryDto>>>> GetTasks(
        Guid projectId,
        [FromQuery] Guid? sprintId,
        [FromQuery] WorkTaskStatus? status,
        [FromQuery] Guid? assigneeId,
        [FromQuery] TaskPriority? priority,
        [FromQuery] TaskType? taskType,
        [FromQuery] Guid? labelId,
        [FromQuery] DateTime? dueFrom,
        [FromQuery] DateTime? dueTo,
        [FromQuery] bool? overdueOnly,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var paged = await _taskService.GetProjectTasksAsync(
            _currentUser.RequiredUserId, projectId, sprintId, status, assigneeId,
            priority, taskType, labelId, dueFrom, dueTo, overdueOnly, search, page, pageSize, ct);
        return Ok(ApiResponse<List<TaskSummaryDto>>.Ok(paged.Items, paged.Meta));
    }

    [HttpPost("projects/{projectId:guid}/tasks")]
    public async Task<ActionResult<ApiResponse<TaskDetailDto>>> CreateTask(
        Guid projectId, [FromBody] CreateTaskRequest req, CancellationToken ct)
    {
        var result = await _taskService.CreateTaskAsync(_currentUser.RequiredUserId, projectId, req, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<TaskDetailDto>.Ok(result));
    }

    [HttpGet("tasks/{taskId:guid}")]
    public async Task<ActionResult<ApiResponse<TaskDetailDto>>> GetTask(Guid taskId, CancellationToken ct)
    {
        var result = await _taskService.GetTaskDetailAsync(_currentUser.RequiredUserId, taskId, ct);
        return Ok(ApiResponse<TaskDetailDto>.Ok(result));
    }

    [HttpPut("tasks/{taskId:guid}")]
    public async Task<ActionResult<ApiResponse<TaskDetailDto>>> UpdateTask(
        Guid taskId, [FromBody] UpdateTaskRequest req, CancellationToken ct)
    {
        var result = await _taskService.UpdateTaskAsync(_currentUser.RequiredUserId, taskId, req, ct);
        return Ok(ApiResponse<TaskDetailDto>.Ok(result));
    }

    [HttpPatch("tasks/{taskId:guid}/assignee")]
    public async Task<ActionResult<ApiResponse<TaskDetailDto>>> UpdateAssignee(
        Guid taskId, [FromBody] UpdateAssigneeRequest req, CancellationToken ct)
    {
        var result = await _taskService.UpdateAssigneeAsync(_currentUser.RequiredUserId, taskId, req, ct);
        return Ok(ApiResponse<TaskDetailDto>.Ok(result));
    }

    [HttpDelete("tasks/{taskId:guid}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteTask(Guid taskId, CancellationToken ct)
    {
        await _taskService.DeleteTaskAsync(_currentUser.RequiredUserId, taskId, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã xóa mềm công việc." }));
    }

    /// <summary>[UC-25 | PRJ:Member+] Kéo-thả chuyển cột Kanban với RowVersion (chặn Member kéo thẳng Done — BR-04, BR-08)</summary>
    [HttpPatch("tasks/{taskId:guid}/move")]
    public async Task<ActionResult<ApiResponse<MoveTaskResultDto>>> MoveTask(
        Guid taskId, [FromBody] MoveTaskRequest req, CancellationToken ct)
    {
        var result = await _taskService.MoveTaskAsync(_currentUser.RequiredUserId, taskId, req, ct);
        return Ok(ApiResponse<MoveTaskResultDto>.Ok(result));
    }

    /// <summary>[UC-25 | PRJ:Member+] Nộp công việc sang In Review chờ PM kiểm duyệt (BR-04)</summary>
    [HttpPost("tasks/{taskId:guid}/submit-review")]
    public async Task<ActionResult<ApiResponse<TaskDetailDto>>> SubmitReview(
        Guid taskId, [FromBody] SubmitReviewRequest? req, CancellationToken ct)
    {
        var result = await _taskService.SubmitForReviewAsync(_currentUser.RequiredUserId, taskId, req, ct);
        return Ok(ApiResponse<TaskDetailDto>.Ok(result));
    }

    /// <summary>[UC-26 | PRJ:PM+] PM phê duyệt hoàn thành công việc (In Review → Done — BR-04)</summary>
    [HttpPost("tasks/{taskId:guid}/review/approve")]
    public async Task<ActionResult<ApiResponse<TaskDetailDto>>> ApproveReview(
        Guid taskId, [FromBody] ApproveReviewRequest? req, CancellationToken ct)
    {
        var result = await _taskService.ApproveReviewAsync(_currentUser.RequiredUserId, taskId, req, ct);
        return Ok(ApiResponse<TaskDetailDto>.Ok(result));
    }

    /// <summary>[UC-26 | PRJ:PM+] PM từ chối &amp; trả về In Progress (bắt buộc nhập reviewNote — BR-04)</summary>
    [HttpPost("tasks/{taskId:guid}/review/reject")]
    public async Task<ActionResult<ApiResponse<TaskDetailDto>>> RejectReview(
        Guid taskId, [FromBody] RejectReviewRequest req, CancellationToken ct)
    {
        var result = await _taskService.RejectReviewAsync(_currentUser.RequiredUserId, taskId, req, ct);
        return Ok(ApiResponse<TaskDetailDto>.Ok(result));
    }

    /// <summary>[UC-26 | PRJ:PM+] Mở lại công việc đã Done (chặn nếu Sprint đã đóng — BR-06)</summary>
    [HttpPost("tasks/{taskId:guid}/reopen")]
    public async Task<ActionResult<ApiResponse<TaskDetailDto>>> ReopenTask(
        Guid taskId, [FromBody] ReopenTaskRequest? req, CancellationToken ct)
    {
        var result = await _taskService.ReopenTaskAsync(_currentUser.RequiredUserId, taskId, req, ct);
        return Ok(ApiResponse<TaskDetailDto>.Ok(result));
    }

    [HttpGet("tasks/{taskId:guid}/reviews")]
    public async Task<ActionResult<ApiResponse<List<TaskReviewDto>>>> GetReviews(Guid taskId, CancellationToken ct)
    {
        var result = await _taskService.GetTaskReviewsAsync(_currentUser.RequiredUserId, taskId, ct);
        return Ok(ApiResponse<List<TaskReviewDto>>.Ok(result));
    }

    [HttpPost("tasks/{taskId:guid}/subtasks")]
    public async Task<ActionResult<ApiResponse<SubtaskDto>>> CreateSubtask(
        Guid taskId, [FromBody] CreateSubtaskRequest req, CancellationToken ct)
    {
        var result = await _taskService.CreateSubtaskAsync(_currentUser.RequiredUserId, taskId, req, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<SubtaskDto>.Ok(result));
    }

    [HttpPatch("tasks/{taskId:guid}/subtasks/{subtaskId:guid}")]
    public async Task<ActionResult<ApiResponse<SubtaskDto>>> UpdateSubtask(
        Guid taskId, Guid subtaskId, [FromBody] UpdateSubtaskRequest req, CancellationToken ct)
    {
        var result = await _taskService.UpdateSubtaskAsync(_currentUser.RequiredUserId, taskId, subtaskId, req, ct);
        return Ok(ApiResponse<SubtaskDto>.Ok(result));
    }

    [HttpDelete("tasks/{taskId:guid}/subtasks/{subtaskId:guid}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteSubtask(Guid taskId, Guid subtaskId, CancellationToken ct)
    {
        await _taskService.DeleteSubtaskAsync(_currentUser.RequiredUserId, taskId, subtaskId, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã xóa Subtask." }));
    }

    [HttpPost("tasks/{taskId:guid}/dependencies")]
    public async Task<ActionResult<ApiResponse<TaskDependencyDto>>> AddDependency(
        Guid taskId, [FromBody] CreateDependencyRequest req, CancellationToken ct)
    {
        var result = await _taskService.AddDependencyAsync(_currentUser.RequiredUserId, taskId, req, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<TaskDependencyDto>.Ok(result));
    }

    [HttpDelete("tasks/{taskId:guid}/dependencies/{dependencyId:guid}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteDependency(Guid taskId, Guid dependencyId, CancellationToken ct)
    {
        await _taskService.DeleteDependencyAsync(_currentUser.RequiredUserId, taskId, dependencyId, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã gỡ liên kết phụ thuộc." }));
    }
}
