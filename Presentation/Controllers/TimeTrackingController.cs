using Aligno.Application.Common;
using Aligno.Application.DTOs.TimeTracking;
using Aligno.Application.Interfaces;
using Aligno.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aligno.Presentation.Controllers;

/// <summary>Nhóm 6: Ghi nhận Thời gian làm việc — Work Timer, Manual TimeLogs &amp; Timesheet (UC-28..UC-30, BR-06, BR-07)</summary>
[ApiController]
[Authorize]
[Route("api/v1")]
public class TimeTrackingController : ControllerBase
{
    private readonly TimeTrackingService _timeService;
    private readonly ICurrentUserService _currentUser;

    public TimeTrackingController(TimeTrackingService timeService, ICurrentUserService currentUser)
    {
        _timeService = timeService;
        _currentUser = currentUser;
    }

    [HttpGet("timers/active")]
    public async Task<ActionResult<ApiResponse<ActiveTimerDto?>>> GetActiveTimer(CancellationToken ct)
    {
        var result = await _timeService.GetActiveTimerAsync(_currentUser.RequiredUserId, ct);
        return Ok(ApiResponse<ActiveTimerDto?>.Ok(result));
    }

    /// <summary>[UC-28 | PRJ:Member+] Bắt đầu Work Timer (tối đa 1 Timer/User, hỗ trợ forceSwitch=true — BR-07)</summary>
    [HttpPost("timers/start")]
    public async Task<ActionResult<ApiResponse<ActiveTimerDto>>> StartTimer([FromBody] StartTimerRequest req, CancellationToken ct)
    {
        var result = await _timeService.StartTimerAsync(_currentUser.RequiredUserId, req, ct);
        return Ok(ApiResponse<ActiveTimerDto>.Ok(result));
    }

    [HttpPost("timers/pause")]
    public async Task<ActionResult<ApiResponse<ActiveTimerDto>>> PauseTimer(CancellationToken ct)
    {
        var result = await _timeService.PauseTimerAsync(_currentUser.RequiredUserId, ct);
        return Ok(ApiResponse<ActiveTimerDto>.Ok(result));
    }

    [HttpPost("timers/resume")]
    public async Task<ActionResult<ApiResponse<ActiveTimerDto>>> ResumeTimer(CancellationToken ct)
    {
        var result = await _timeService.ResumeTimerAsync(_currentUser.RequiredUserId, ct);
        return Ok(ApiResponse<ActiveTimerDto>.Ok(result));
    }

    /// <summary>[UC-28 | Auth] Dừng Work Timer và tự động tạo bản ghi TimeLog (Source=WorkTimer)</summary>
    [HttpPost("timers/stop")]
    public async Task<ActionResult<ApiResponse<TimeLogDto>>> StopTimer([FromBody] StopTimerRequest? req, CancellationToken ct)
    {
        var result = await _timeService.StopTimerAsync(_currentUser.RequiredUserId, req, ct);
        return Ok(ApiResponse<TimeLogDto>.Ok(result));
    }

    [HttpDelete("timers/discard")]
    public async Task<ActionResult<ApiResponse<object>>> DiscardTimer(CancellationToken ct)
    {
        await _timeService.DiscardTimerAsync(_currentUser.RequiredUserId, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã hủy phiên bấm giờ nháp." }));
    }

    [HttpGet("tasks/{taskId:guid}/time-logs")]
    public async Task<ActionResult<ApiResponse<List<TimeLogDto>>>> GetTaskTimeLogs(Guid taskId, CancellationToken ct)
    {
        var result = await _timeService.GetTaskTimeLogsAsync(_currentUser.RequiredUserId, taskId, ct);
        return Ok(ApiResponse<List<TimeLogDto>>.Ok(result));
    }

    [HttpPost("tasks/{taskId:guid}/time-logs")]
    public async Task<ActionResult<ApiResponse<TimeLogDto>>> CreateManualTimeLog(
        Guid taskId, [FromBody] CreateManualTimeLogRequest req, CancellationToken ct)
    {
        var result = await _timeService.CreateManualTimeLogAsync(_currentUser.RequiredUserId, taskId, req, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<TimeLogDto>.Ok(result));
    }

    [HttpPut("time-logs/{timeLogId:guid}")]
    public async Task<ActionResult<ApiResponse<TimeLogDto>>> UpdateTimeLog(
        Guid timeLogId, [FromBody] UpdateTimeLogRequest req, CancellationToken ct)
    {
        var result = await _timeService.UpdateTimeLogAsync(_currentUser.RequiredUserId, timeLogId, req, ct);
        return Ok(ApiResponse<TimeLogDto>.Ok(result));
    }

    [HttpDelete("time-logs/{timeLogId:guid}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteTimeLog(Guid timeLogId, CancellationToken ct)
    {
        await _timeService.DeleteTimeLogAsync(_currentUser.RequiredUserId, timeLogId, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã xóa bản ghi thời gian." }));
    }

    /// <summary>[UC-30 | PRJ:Viewer+] Báo cáo Timesheet &amp; so sánh Estimate vs Actual theo Dự án</summary>
    [HttpGet("projects/{projectId:guid}/timesheet")]
    public async Task<ActionResult<ApiResponse<ProjectTimesheetDto>>> GetProjectTimesheet(
        Guid projectId,
        [FromQuery] Guid? sprintId,
        [FromQuery] Guid? memberId,
        [FromQuery] DateOnly? fromDate,
        [FromQuery] DateOnly? toDate,
        CancellationToken ct)
    {
        var result = await _timeService.GetProjectTimesheetAsync(
            _currentUser.RequiredUserId, projectId, sprintId, memberId, fromDate, toDate, ct);
        return Ok(ApiResponse<ProjectTimesheetDto>.Ok(result));
    }
}
