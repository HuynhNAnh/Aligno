using System.Text.Json;
using Aligno.Application.Common;
using Aligno.Application.DTOs.Tasks;
using Aligno.Application.DTOs.TimeTracking;
using Aligno.Application.Interfaces;
using Aligno.Domain.Entities;
using Aligno.Domain.Enums;
using Aligno.Domain.Exceptions;
using Aligno.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.Services;

public class TimeTrackingService
{
    private readonly AlignoDbContext _db;
    private readonly IPermissionService _permissions;
    private readonly IRealtimeNotifier _realtime;

    public TimeTrackingService(
        AlignoDbContext db,
        IPermissionService permissions,
        IRealtimeNotifier realtime)
    {
        _db = db;
        _permissions = permissions;
        _realtime = realtime;
    }

    public async Task<ActiveTimerDto?> GetActiveTimerAsync(Guid userId, CancellationToken ct = default)
    {
        var timer = await _db.ActiveTimers.AsNoTracking()
            .Include(t => t.Task)
            .FirstOrDefaultAsync(t => t.UserId == userId, ct);

        return timer is null ? null : MapActiveTimer(timer);
    }

    public async Task<ActiveTimerDto> StartTimerAsync(Guid userId, StartTimerRequest req, CancellationToken ct = default)
    {
        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == req.TaskId, ct)
                   ?? throw new NotFoundException("Không tìm thấy công việc.");

        var access = await _permissions.EnsureProjectRoleAsync(userId, task.ProjectId, ProjectRole.TeamMember, requireWrite: true, ct);

        if (task.IsLocked)
            throw new ForbiddenException("Công việc thuộc Sprint đã đóng, không thể bấm giờ (BR-06).", ErrorCodes.TaskLocked);

        var existing = await _db.ActiveTimers
            .Include(t => t.Task)
            .FirstOrDefaultAsync(t => t.UserId == userId, ct);

        var now = DateTime.UtcNow;

        if (existing is not null)
        {
            if (existing.TaskId == req.TaskId)
            {
                if (existing.IsPaused)
                {
                    existing.IsPaused = false;
                    existing.StartedAt = now;
                    existing.PausedAt = null;
                    existing.AutoPausedBySystem = false;
                    if (!string.IsNullOrWhiteSpace(req.Note)) existing.Note = req.Note.Trim();
                    await _db.SaveChangesAsync(ct);

                    var resumedDto = MapActiveTimer(existing);
                    await _realtime.SendToUserAsync(userId, "TimerStateSynced", new { state = "Running", activeTimer = resumedDto }, ct);
                    return resumedDto;
                }
                return MapActiveTimer(existing);
            }

            if (!req.ForceSwitch)
            {
                throw new ConflictException(
                    $"Bạn đang chạy bộ đếm giờ trên công việc {existing.Task.TaskCode}. Gửi forceSwitch=true để dừng & lưu phiên cũ trước khi chuyển (BR-07).",
                    ErrorCodes.TimerAlreadyRunning,
                    MapActiveTimer(existing));
            }

            // Force switch: stop & save previous timer inside transaction
            await using var tx = await _db.Database.BeginTransactionAsync(ct);
            await FinalizeTimerInternalAsync(existing, now, existing.Note, ct);

            var switched = new ActiveTimer
            {
                UserId = userId,
                TaskId = task.Id,
                StartedAt = now,
                AccumulatedSeconds = 0,
                IsPaused = false,
                Note = req.Note?.Trim()
            };
            _db.ActiveTimers.Add(switched);
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            switched.Task = task;
            var switchedDto = MapActiveTimer(switched);
            await _realtime.SendToUserAsync(userId, "TimerStateSynced", new { state = "Running", activeTimer = switchedDto }, ct);
            return switchedDto;
        }

        var timer = new ActiveTimer
        {
            UserId = userId,
            TaskId = task.Id,
            StartedAt = now,
            AccumulatedSeconds = 0,
            IsPaused = false,
            Note = req.Note?.Trim()
        };
        _db.ActiveTimers.Add(timer);
        await _db.SaveChangesAsync(ct);

        timer.Task = task;
        var dto = MapActiveTimer(timer);
        await _realtime.SendToUserAsync(userId, "TimerStateSynced", new { state = "Running", activeTimer = dto }, ct);
        return dto;
    }

    public async Task<ActiveTimerDto> PauseTimerAsync(Guid userId, CancellationToken ct = default)
    {
        var timer = await _db.ActiveTimers
            .Include(t => t.Task)
            .FirstOrDefaultAsync(t => t.UserId == userId, ct)
            ?? throw new NotFoundException("Bạn hiện không có bộ đếm giờ nào đang chạy.");

        if (!timer.IsPaused)
        {
            var now = DateTime.UtcNow;
            var elapsed = (int)Math.Max(0, (now - timer.StartedAt).TotalSeconds);
            timer.AccumulatedSeconds += elapsed;
            timer.IsPaused = true;
            timer.PausedAt = now;
            await _db.SaveChangesAsync(ct);
        }

        var dto = MapActiveTimer(timer);
        await _realtime.SendToUserAsync(userId, "TimerStateSynced", new { state = "Paused", activeTimer = dto }, ct);
        return dto;
    }

    public async Task<ActiveTimerDto> ResumeTimerAsync(Guid userId, CancellationToken ct = default)
    {
        var timer = await _db.ActiveTimers
            .Include(t => t.Task)
            .FirstOrDefaultAsync(t => t.UserId == userId, ct)
            ?? throw new NotFoundException("Bạn hiện không có bộ đếm giờ nào đang tạm dừng.");

        await _permissions.EnsureProjectRoleAsync(userId, timer.Task.ProjectId, ProjectRole.TeamMember, requireWrite: true, ct);

        if (timer.IsPaused)
        {
            timer.IsPaused = false;
            timer.StartedAt = DateTime.UtcNow;
            timer.PausedAt = null;
            timer.AutoPausedBySystem = false;
            await _db.SaveChangesAsync(ct);
        }

        var dto = MapActiveTimer(timer);
        await _realtime.SendToUserAsync(userId, "TimerStateSynced", new { state = "Running", activeTimer = dto }, ct);
        return dto;
    }

    public async Task<TimeLogDto> StopTimerAsync(Guid userId, StopTimerRequest? req, CancellationToken ct = default)
    {
        var timer = await _db.ActiveTimers
            .Include(t => t.Task).ThenInclude(task => task.Project)
            .Include(t => t.Task).ThenInclude(task => task.Sprint)
            .FirstOrDefaultAsync(t => t.UserId == userId, ct)
            ?? throw new NotFoundException("Bạn hiện không có bộ đếm giờ nào đang chạy.");

        await _permissions.EnsureProjectRoleAsync(userId, timer.Task.ProjectId, ProjectRole.TeamMember, requireWrite: true, ct);

        if (timer.Task.IsLocked)
            throw new ForbiddenException("Công việc đã bị khóa, không thể lưu TimeLog (BR-06).", ErrorCodes.TaskLocked);

        var now = DateTime.UtcNow;
        var log = await FinalizeTimerInternalAsync(timer, now, req?.Description ?? timer.Note, ct);

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = timer.Task.Project.WorkspaceId,
            ProjectId = timer.Task.ProjectId,
            TaskId = timer.TaskId,
            ActorId = userId,
            ActionType = "TIMELOG_RECORDED",
            NewValueJson = JsonSerializer.Serialize(new { log.DurationMinutes, source = "WorkTimer" })
        });

        await _db.SaveChangesAsync(ct);

        await _realtime.SendToUserAsync(userId, "TimerStateSynced", new { state = "Stopped", activeTimer = (object?)null }, ct);
        await _realtime.SendToProjectAsync(timer.Task.ProjectId, "TaskUpdated", new
        {
            taskId = timer.TaskId,
            changedFields = new { totalLoggedMinutes = timer.Task.TotalLoggedMinutes },
            rowVersion = FractionalIndexHelper.ToBase64RowVersion(timer.Task.RowVersion)
        }, ct);

        var user = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == userId, ct);
        return new TimeLogDto(
            log.Id, log.TaskId, timer.Task.TaskCode, timer.Task.Title,
            log.SprintId, timer.Task.Sprint?.Name,
            new UserChipDto(user.Id, user.FullName, user.Email, user.AvatarUrl),
            log.WorkDate, log.DurationMinutes, log.Description, log.Source, log.IsLocked, log.CreatedAt);
    }

    public async Task DiscardTimerAsync(Guid userId, CancellationToken ct = default)
    {
        var timer = await _db.ActiveTimers.FirstOrDefaultAsync(t => t.UserId == userId, ct);
        if (timer is not null)
        {
            _db.ActiveTimers.Remove(timer);
            await _db.SaveChangesAsync(ct);
        }

        await _realtime.SendToUserAsync(userId, "TimerStateSynced", new { state = "Stopped", activeTimer = (object?)null }, ct);
    }

    // --- TimeLogs (UC-29) ---

    public async Task<List<TimeLogDto>> GetTaskTimeLogsAsync(Guid userId, Guid taskId, CancellationToken ct = default)
    {
        var task = await _db.Tasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == taskId, ct)
                   ?? throw new NotFoundException("Không tìm thấy công việc.");

        await _permissions.EnsureProjectRoleAsync(userId, task.ProjectId, ProjectRole.Viewer, requireWrite: false, ct);

        return await _db.TimeLogs.AsNoTracking()
            .Where(tl => tl.TaskId == taskId)
            .Include(tl => tl.User)
            .Include(tl => tl.Task)
            .Include(tl => tl.Sprint)
            .OrderByDescending(tl => tl.WorkDate)
            .ThenByDescending(tl => tl.CreatedAt)
            .Select(tl => new TimeLogDto(
                tl.Id, tl.TaskId, tl.Task.TaskCode, tl.Task.Title,
                tl.SprintId, tl.Sprint != null ? tl.Sprint.Name : null,
                new UserChipDto(tl.User.Id, tl.User.FullName, tl.User.Email, tl.User.AvatarUrl),
                tl.WorkDate, tl.DurationMinutes, tl.Description, tl.Source, tl.IsLocked, tl.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task<TimeLogDto> CreateManualTimeLogAsync(Guid userId, Guid taskId, CreateManualTimeLogRequest req, CancellationToken ct = default)
    {
        if (req.DurationMinutes <= 0)
            throw new ValidationAppException("Thời lượng làm việc phải lớn hơn 0 phút (BR-07).", ErrorCodes.ValidationFailed);

        var task = await _db.Tasks
            .Include(t => t.Project)
            .Include(t => t.Sprint)
            .FirstOrDefaultAsync(t => t.Id == taskId, ct)
            ?? throw new NotFoundException("Không tìm thấy công việc.");

        await _permissions.EnsureProjectRoleAsync(userId, task.ProjectId, ProjectRole.TeamMember, requireWrite: true, ct);

        if (task.IsLocked)
            throw new ForbiddenException("Công việc thuộc Sprint đã đóng, không thể ghi nhận thời gian (BR-06).", ErrorCodes.TaskLocked);

        var now = DateTime.UtcNow;
        var log = new TimeLog
        {
            TaskId = taskId,
            SprintId = task.SprintId,
            UserId = userId,
            WorkDate = req.WorkDate,
            DurationMinutes = req.DurationMinutes,
            Description = req.Description?.Trim(),
            Source = TimeLogSource.Manual,
            IsLocked = false,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.TimeLogs.Add(log);
        task.TotalLoggedMinutes += req.DurationMinutes;

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = task.Project.WorkspaceId,
            ProjectId = task.ProjectId,
            TaskId = task.Id,
            ActorId = userId,
            ActionType = "TIMELOG_RECORDED",
            NewValueJson = JsonSerializer.Serialize(new { req.DurationMinutes, workDate = req.WorkDate.ToString("yyyy-MM-dd"), source = "Manual" })
        });

        await _db.SaveChangesAsync(ct);

        await _realtime.SendToProjectAsync(task.ProjectId, "TaskUpdated", new
        {
            taskId = task.Id,
            changedFields = new { totalLoggedMinutes = task.TotalLoggedMinutes },
            rowVersion = FractionalIndexHelper.ToBase64RowVersion(task.RowVersion)
        }, ct);

        var user = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == userId, ct);
        return new TimeLogDto(
            log.Id, log.TaskId, task.TaskCode, task.Title,
            log.SprintId, task.Sprint?.Name,
            new UserChipDto(user.Id, user.FullName, user.Email, user.AvatarUrl),
            log.WorkDate, log.DurationMinutes, log.Description, log.Source, log.IsLocked, log.CreatedAt);
    }

    public async Task<TimeLogDto> UpdateTimeLogAsync(Guid userId, Guid timeLogId, UpdateTimeLogRequest req, CancellationToken ct = default)
    {
        if (req.DurationMinutes <= 0)
            throw new ValidationAppException("Thời lượng làm việc phải lớn hơn 0 phút (BR-07).", ErrorCodes.ValidationFailed);

        var log = await _db.TimeLogs
            .Include(tl => tl.Task).ThenInclude(t => t.Sprint)
            .Include(tl => tl.User)
            .FirstOrDefaultAsync(tl => tl.Id == timeLogId, ct)
            ?? throw new NotFoundException("Không tìm thấy bản ghi thời gian.");

        await _permissions.EnsureProjectRoleAsync(userId, log.Task.ProjectId, ProjectRole.TeamMember, requireWrite: true, ct);

        if (log.IsLocked || log.Task.IsLocked)
            throw new ForbiddenException("Nhật ký thời gian thuộc Sprint đã đóng nên đã bị khóa (BR-06).", ErrorCodes.TaskLocked);

        // BR-07: Members can only edit their own TimeLogs
        if (log.UserId != userId)
            throw new ForbiddenException("Bạn chỉ có thể chỉnh sửa nhật ký thời gian của chính mình (BR-07).");

        var diff = req.DurationMinutes - log.DurationMinutes;
        log.WorkDate = req.WorkDate;
        log.DurationMinutes = req.DurationMinutes;
        log.Description = req.Description?.Trim();
        log.Task.TotalLoggedMinutes = Math.Max(0, log.Task.TotalLoggedMinutes + diff);

        await _db.SaveChangesAsync(ct);

        return new TimeLogDto(
            log.Id, log.TaskId, log.Task.TaskCode, log.Task.Title,
            log.SprintId, log.Task.Sprint?.Name,
            new UserChipDto(log.User.Id, log.User.FullName, log.User.Email, log.User.AvatarUrl),
            log.WorkDate, log.DurationMinutes, log.Description, log.Source, log.IsLocked, log.CreatedAt);
    }

    public async Task DeleteTimeLogAsync(Guid userId, Guid timeLogId, CancellationToken ct = default)
    {
        var log = await _db.TimeLogs
            .Include(tl => tl.Task)
            .FirstOrDefaultAsync(tl => tl.Id == timeLogId, ct)
            ?? throw new NotFoundException("Không tìm thấy bản ghi thời gian.");

        await _permissions.EnsureProjectRoleAsync(userId, log.Task.ProjectId, ProjectRole.TeamMember, requireWrite: true, ct);

        if (log.IsLocked || log.Task.IsLocked)
            throw new ForbiddenException("Nhật ký thời gian đã bị khóa sau khi đóng Sprint (BR-06).", ErrorCodes.TaskLocked);

        if (log.UserId != userId)
            throw new ForbiddenException("Bạn chỉ có thể xóa nhật ký thời gian của chính mình (BR-07).");

        log.Task.TotalLoggedMinutes = Math.Max(0, log.Task.TotalLoggedMinutes - log.DurationMinutes);
        _db.TimeLogs.Remove(log);
        await _db.SaveChangesAsync(ct);
    }

    // --- Timesheet (UC-30) ---

    public async Task<ProjectTimesheetDto> GetProjectTimesheetAsync(
        Guid userId,
        Guid projectId,
        Guid? sprintId = null,
        Guid? memberId = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken ct = default)
    {
        var access = await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.Viewer, requireWrite: false, ct);

        var logsQuery = _db.TimeLogs.AsNoTracking()
            .Where(tl => tl.Task.ProjectId == projectId);

        // RBAC matrix: Team Member sees only their own timesheet; PM/WS Admin/Owner/Viewer see full/aggregated
        if (access.EffectiveProjectRole == ProjectRole.TeamMember && !access.IsWorkspaceAdminOrOwner)
        {
            logsQuery = logsQuery.Where(tl => tl.UserId == userId);
        }
        else if (memberId.HasValue)
        {
            logsQuery = logsQuery.Where(tl => tl.UserId == memberId.Value);
        }

        if (sprintId.HasValue) logsQuery = logsQuery.Where(tl => tl.SprintId == sprintId.Value);
        if (fromDate.HasValue) logsQuery = logsQuery.Where(tl => tl.WorkDate >= fromDate.Value);
        if (toDate.HasValue) logsQuery = logsQuery.Where(tl => tl.WorkDate <= toDate.Value);

        var logs = await logsQuery
            .Include(tl => tl.User)
            .Include(tl => tl.Task)
            .Include(tl => tl.Sprint)
            .OrderByDescending(tl => tl.WorkDate)
            .ThenByDescending(tl => tl.CreatedAt)
            .ToListAsync(ct);

        var logDtos = logs.Select(tl => new TimeLogDto(
            tl.Id, tl.TaskId, tl.Task.TaskCode, tl.Task.Title,
            tl.SprintId, tl.Sprint?.Name,
            new UserChipDto(tl.User.Id, tl.User.FullName, tl.User.Email, tl.User.AvatarUrl),
            tl.WorkDate, tl.DurationMinutes, tl.Description, tl.Source, tl.IsLocked, tl.CreatedAt)).ToList();

        var byMember = logs
            .GroupBy(tl => tl.UserId)
            .Select(g =>
            {
                var u = g.First().User;
                var mins = g.Sum(x => x.DurationMinutes);
                return new MemberTimesheetSummaryDto(
                    new UserChipDto(u.Id, u.FullName, u.Email, u.AvatarUrl),
                    mins,
                    Math.Round(mins / 60m, 2),
                    g.Count());
            })
            .OrderByDescending(x => x.TotalMinutes)
            .ToList();

        var tasksQuery = _db.Tasks.AsNoTracking().Where(t => t.ProjectId == projectId);
        if (sprintId.HasValue) tasksQuery = tasksQuery.Where(t => t.SprintId == sprintId.Value);
        if (access.EffectiveProjectRole == ProjectRole.TeamMember && !access.IsWorkspaceAdminOrOwner)
        {
            tasksQuery = tasksQuery.Where(t => t.AssigneeId == userId);
        }
        else if (memberId.HasValue)
        {
            tasksQuery = tasksQuery.Where(t => t.AssigneeId == memberId.Value);
        }

        var tasks = await tasksQuery.OrderBy(t => t.TaskCode).ToListAsync(ct);
        var estimateVsActual = tasks.Select(t =>
        {
            var est = t.EstimateHours ?? 0m;
            var actual = Math.Round(t.TotalLoggedMinutes / 60m, 2);
            return new TaskEstimateVsActualDto(
                t.Id, t.TaskCode, t.Title, t.Status, est, actual,
                Math.Round(actual - est, 2),
                est > 0 && actual > est);
        }).ToList();

        var totalMins = logs.Sum(x => x.DurationMinutes);
        return new ProjectTimesheetDto(
            projectId,
            totalMins,
            Math.Round(totalMins / 60m, 2),
            Math.Round(tasks.Sum(t => t.EstimateHours ?? 0m), 2),
            byMember,
            estimateVsActual,
            logDtos);
    }

    private async Task<TimeLog> FinalizeTimerInternalAsync(ActiveTimer timer, DateTime now, string? description, CancellationToken ct)
    {
        var elapsed = timer.IsPaused ? 0 : (int)Math.Max(0, (now - timer.StartedAt).TotalSeconds);
        var totalSeconds = timer.AccumulatedSeconds + elapsed;
        var totalMinutes = Math.Max(1, (int)Math.Ceiling(totalSeconds / 60.0));

        var log = new TimeLog
        {
            TaskId = timer.TaskId,
            SprintId = timer.Task.SprintId,
            UserId = timer.UserId,
            WorkDate = DateOnly.FromDateTime(now),
            DurationMinutes = totalMinutes,
            Description = description?.Trim(),
            Source = TimeLogSource.WorkTimer,
            IsLocked = false,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.TimeLogs.Add(log);
        timer.Task.TotalLoggedMinutes += totalMinutes;
        _db.ActiveTimers.Remove(timer);
        await Task.CompletedTask;
        return log;
    }

    private static ActiveTimerDto MapActiveTimer(ActiveTimer t)
    {
        var liveElapsed = t.IsPaused ? 0 : (int)Math.Max(0, (DateTime.UtcNow - t.StartedAt).TotalSeconds);
        return new ActiveTimerDto(
            t.Id, t.UserId, t.TaskId, t.Task.ProjectId, t.Task.TaskCode, t.Task.Title,
            t.StartedAt, t.AccumulatedSeconds, t.AccumulatedSeconds + liveElapsed,
            t.IsPaused, t.PausedAt, t.Note, t.AutoPausedBySystem);
    }
}
