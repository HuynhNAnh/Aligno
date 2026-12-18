using System.Text.Json;
using Aligno.Application.Common;
using Aligno.Application.DTOs.Projects;
using Aligno.Application.DTOs.Sprints;
using Aligno.Application.DTOs.Tasks;
using Aligno.Application.Interfaces;
using Aligno.Domain.Entities;
using Aligno.Domain.Enums;
using Aligno.Domain.Exceptions;
using Aligno.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.Services;

public class SprintService
{
    private readonly AlignoDbContext _db;
    private readonly IPermissionService _permissions;
    private readonly IRealtimeNotifier _realtime;
    private readonly INotificationDispatcher _notifications;

    public SprintService(
        AlignoDbContext db,
        IPermissionService permissions,
        IRealtimeNotifier realtime,
        INotificationDispatcher notifications)
    {
        _db = db;
        _permissions = permissions;
        _realtime = realtime;
        _notifications = notifications;
    }

    public async Task<BacklogResponseDto> GetBacklogAsync(Guid userId, Guid projectId, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.Viewer, requireWrite: false, ct);

        var sprints = await _db.Sprints.AsNoTracking()
            .Where(s => s.ProjectId == projectId && s.Status != SprintStatus.Completed)
            .OrderByDescending(s => s.Status == SprintStatus.Active)
            .ThenBy(s => s.StartDate)
            .ToListAsync(ct);

        var sprintIds = sprints.Select(s => s.Id).ToList();

        var allRelevantTasks = await TaskService.QueryTaskSummariesAsync(
            _db,
            _db.Tasks.AsNoTracking().Where(t => t.ProjectId == projectId && (t.SprintId == null || sprintIds.Contains(t.SprintId.Value))),
            ct);

        var sprintGroups = sprints.Select(s =>
        {
            var sTasks = allRelevantTasks.Where(t => t.SprintId == s.Id).OrderBy(t => t.BacklogRank).ThenBy(t => t.BoardOrder).ToList();
            var doneCount = sTasks.Count(t => t.Status == WorkTaskStatus.Done);
            var dto = MapSprintDto(s, sTasks.Count(t => t.Status != WorkTaskStatus.Cancelled), doneCount);
            return new SprintWithTasksDto(dto, sTasks);
        }).ToList();

        var backlogTasks = allRelevantTasks
            .Where(t => t.SprintId == null)
            .OrderBy(t => t.BacklogRank)
            .ThenBy(t => t.CreatedAt)
            .ToList();

        return new BacklogResponseDto(projectId, sprintGroups, backlogTasks);
    }

    public async Task<decimal> ReorderBacklogAsync(Guid userId, Guid projectId, ReorderBacklogRequest req, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.ProjectManager, requireWrite: true, ct);

        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == req.TaskId && t.ProjectId == projectId, ct)
                   ?? throw new NotFoundException("Không tìm thấy công việc trong dự án.");

        decimal newRank;
        bool needsRebalance = false;

        if (req.NewBacklogRank.HasValue)
        {
            newRank = Math.Round(req.NewBacklogRank.Value, 6);
        }
        else
        {
            decimal? prevRank = req.PrevTaskId.HasValue
                ? await _db.Tasks.AsNoTracking().Where(t => t.Id == req.PrevTaskId.Value).Select(t => (decimal?)t.BacklogRank).FirstOrDefaultAsync(ct)
                : null;
            decimal? nextRank = req.NextTaskId.HasValue
                ? await _db.Tasks.AsNoTracking().Where(t => t.Id == req.NextTaskId.Value).Select(t => (decimal?)t.BacklogRank).FirstOrDefaultAsync(ct)
                : null;
            (newRank, needsRebalance) = FractionalIndexHelper.ComputePosition(prevRank, nextRank);
        }

        task.BacklogRank = newRank;
        await _db.SaveChangesAsync(ct);

        if (needsRebalance)
        {
            var items = await _db.Tasks
                .Where(t => t.ProjectId == projectId && t.SprintId == task.SprintId)
                .OrderBy(t => t.BacklogRank)
                .ThenBy(t => t.UpdatedAt)
                .ToListAsync(ct);

            for (int i = 0; i < items.Count; i++)
            {
                items[i].BacklogRank = (i + 1) * FractionalIndexHelper.Step;
            }
            await _db.SaveChangesAsync(ct);
            newRank = task.BacklogRank;
        }

        await _realtime.SendToProjectAsync(projectId, "BacklogReordered", new { taskId = task.Id, newBacklogRank = newRank }, ct);
        return newRank;
    }

    public async Task<List<SprintDto>> GetSprintsAsync(Guid userId, Guid projectId, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.Viewer, requireWrite: false, ct);

        var sprints = await _db.Sprints.AsNoTracking()
            .Where(s => s.ProjectId == projectId)
            .OrderByDescending(s => s.Status == SprintStatus.Active)
            .ThenByDescending(s => s.StartDate)
            .ToListAsync(ct);

        var stats = await _db.Tasks.AsNoTracking()
            .Where(t => t.ProjectId == projectId && t.SprintId != null && t.Status != WorkTaskStatus.Cancelled)
            .GroupBy(t => t.SprintId!.Value)
            .Select(g => new { SprintId = g.Key, Total = g.Count(), Done = g.Count(x => x.Status == WorkTaskStatus.Done) })
            .ToDictionaryAsync(x => x.SprintId, ct);

        return sprints.Select(s =>
        {
            var st = stats.GetValueOrDefault(s.Id);
            return MapSprintDto(s, st?.Total ?? 0, st?.Done ?? 0);
        }).ToList();
    }

    public async Task<SprintDto> CreateSprintAsync(Guid userId, Guid projectId, CreateSprintRequest req, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.ProjectManager, requireWrite: true, ct);

        if (req.EndDate <= req.StartDate)
            throw new ValidationAppException("Ngày kết thúc Sprint phải lớn hơn ngày bắt đầu (BR-03).");

        var now = DateTime.UtcNow;
        var sprint = new Sprint
        {
            ProjectId = projectId,
            Name = req.Name.Trim(),
            Goal = req.Goal?.Trim(),
            Status = SprintStatus.Planned,
            StartDate = req.StartDate,
            EndDate = req.EndDate,
            CreatedById = userId,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.Sprints.Add(sprint);
        await _db.SaveChangesAsync(ct);
        return MapSprintDto(sprint, 0, 0);
    }

    public async Task<SprintDto> UpdateSprintAsync(Guid userId, Guid sprintId, UpdateSprintRequest req, CancellationToken ct = default)
    {
        var sprint = await _db.Sprints.FirstOrDefaultAsync(s => s.Id == sprintId, ct)
                     ?? throw new NotFoundException("Không tìm thấy Sprint.");

        await _permissions.EnsureProjectRoleAsync(userId, sprint.ProjectId, ProjectRole.ProjectManager, requireWrite: true, ct);

        if (sprint.Status == SprintStatus.Completed)
            throw new ForbiddenException("Không thể chỉnh sửa Sprint đã hoàn tất (Completed).", ErrorCodes.TaskLocked);

        if (req.EndDate <= req.StartDate)
            throw new ValidationAppException("Ngày kết thúc Sprint phải lớn hơn ngày bắt đầu (BR-03).");

        sprint.Name = req.Name.Trim();
        sprint.Goal = req.Goal?.Trim();
        sprint.StartDate = req.StartDate;
        sprint.EndDate = req.EndDate;
        await _db.SaveChangesAsync(ct);

        var total = await _db.Tasks.CountAsync(t => t.SprintId == sprint.Id && t.Status != WorkTaskStatus.Cancelled, ct);
        var done = await _db.Tasks.CountAsync(t => t.SprintId == sprint.Id && t.Status == WorkTaskStatus.Done, ct);
        return MapSprintDto(sprint, total, done);
    }

    public async Task DeleteSprintAsync(Guid userId, Guid sprintId, CancellationToken ct = default)
    {
        var sprint = await _db.Sprints.FirstOrDefaultAsync(s => s.Id == sprintId, ct)
                     ?? throw new NotFoundException("Không tìm thấy Sprint.");

        await _permissions.EnsureProjectRoleAsync(userId, sprint.ProjectId, ProjectRole.ProjectManager, requireWrite: true, ct);

        if (sprint.Status != SprintStatus.Planned)
        {
            throw new ConflictException("Chỉ có thể xóa Sprint ở trạng thái Planned.");
        }

        var tasks = await _db.Tasks.Where(t => t.SprintId == sprintId).ToListAsync(ct);
        foreach (var t in tasks)
        {
            t.SprintId = null;
            t.ColumnId = null;
            t.Status = WorkTaskStatus.Backlog;
        }

        _db.Sprints.Remove(sprint);
        await _db.SaveChangesAsync(ct);
    }

    public async Task AddTasksToSprintAsync(Guid userId, Guid sprintId, AddTasksToSprintRequest req, CancellationToken ct = default)
    {
        var sprint = await _db.Sprints.FirstOrDefaultAsync(s => s.Id == sprintId, ct)
                     ?? throw new NotFoundException("Không tìm thấy Sprint.");

        await _permissions.EnsureProjectRoleAsync(userId, sprint.ProjectId, ProjectRole.ProjectManager, requireWrite: true, ct);

        if (sprint.Status == SprintStatus.Completed)
            throw new ForbiddenException("Không thể thêm công việc vào Sprint đã đóng.", ErrorCodes.TaskLocked);

        var tasks = await _db.Tasks
            .Where(t => t.ProjectId == sprint.ProjectId && req.TaskIds.Contains(t.Id))
            .ToListAsync(ct);

        BoardColumn? todoColumn = null;
        decimal maxOrder = 0m;
        if (sprint.Status == SprintStatus.Active)
        {
            todoColumn = await _db.BoardColumns
                .Where(c => c.ProjectId == sprint.ProjectId)
                .OrderBy(c => c.ColumnCategory == ColumnCategory.ToDo ? 0 : 1)
                .ThenBy(c => c.SortOrder)
                .FirstOrDefaultAsync(ct);

            if (todoColumn is not null)
            {
                maxOrder = await _db.Tasks
                    .Where(t => t.SprintId == sprint.Id && t.ColumnId == todoColumn.Id)
                    .Select(t => (decimal?)t.BoardOrder)
                    .MaxAsync(ct) ?? 0m;
            }
        }

        foreach (var task in tasks)
        {
            if (task.IsLocked)
                throw new ForbiddenException($"Công việc {task.TaskCode} đã bị khóa.", ErrorCodes.TaskLocked);

            task.SprintId = sprint.Id;
            if (sprint.Status == SprintStatus.Active && todoColumn is not null)
            {
                maxOrder += FractionalIndexHelper.Step;
                task.ColumnId = todoColumn.Id;
                task.Status = ProjectService.MapCategoryToStatus(todoColumn.ColumnCategory);
                task.BoardOrder = maxOrder;
            }
        }

        await _db.SaveChangesAsync(ct);

        if (sprint.Status == SprintStatus.Active)
        {
            await UpsertTodaySnapshotAsync(sprint.Id, ct);
        }
    }

    public async Task RemoveTaskFromSprintAsync(Guid userId, Guid sprintId, Guid taskId, CancellationToken ct = default)
    {
        var sprint = await _db.Sprints.FirstOrDefaultAsync(s => s.Id == sprintId, ct)
                     ?? throw new NotFoundException("Không tìm thấy Sprint.");

        await _permissions.EnsureProjectRoleAsync(userId, sprint.ProjectId, ProjectRole.ProjectManager, requireWrite: true, ct);

        if (sprint.Status == SprintStatus.Completed)
            throw new ForbiddenException("Không thể rút công việc khỏi Sprint đã hoàn tất.", ErrorCodes.TaskLocked);

        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId && t.SprintId == sprintId, ct)
                   ?? throw new NotFoundException("Không tìm thấy công việc trong Sprint này.");

        if (task.IsLocked)
            throw new ForbiddenException("Công việc đã bị khóa.", ErrorCodes.TaskLocked);

        task.SprintId = null;
        task.ColumnId = null;
        task.Status = WorkTaskStatus.Backlog;
        task.BoardOrder = 0m;
        await _db.SaveChangesAsync(ct);

        if (sprint.Status == SprintStatus.Active)
        {
            await UpsertTodaySnapshotAsync(sprint.Id, ct);
        }
    }

    public async Task<SprintDto> StartSprintAsync(Guid userId, Guid sprintId, CancellationToken ct = default)
    {
        var sprint = await _db.Sprints.FirstOrDefaultAsync(s => s.Id == sprintId, ct)
                     ?? throw new NotFoundException("Không tìm thấy Sprint.");

        var access = await _permissions.EnsureProjectRoleAsync(userId, sprint.ProjectId, ProjectRole.ProjectManager, requireWrite: true, ct);

        if (sprint.Status != SprintStatus.Planned)
            throw new ConflictException("Chỉ có thể bắt đầu Sprint đang ở trạng thái Planned.");

        // BR-05: Max 1 Active Sprint per project
        var hasActive = await _db.Sprints.AnyAsync(s => s.ProjectId == sprint.ProjectId && s.Status == SprintStatus.Active, ct);
        if (hasActive)
        {
            throw new ConflictException(
                "Dự án đã có 01 Sprint đang hoạt động (Active). Không thể kích hoạt đồng thời nhiều Sprint (BR-05).",
                ErrorCodes.ActiveSprintExists);
        }

        var sprintTasks = await _db.Tasks
            .Where(t => t.SprintId == sprint.Id && t.Status != WorkTaskStatus.Cancelled)
            .OrderBy(t => t.BacklogRank)
            .ToListAsync(ct);

        // BR-05: Cannot start empty sprint
        if (sprintTasks.Count == 0)
        {
            throw new ValidationAppException(
                "Không thể bắt đầu Sprint rỗng (0 công việc). Hãy kéo công việc từ Product Backlog vào Sprint trước (BR-05).",
                ErrorCodes.EmptySprint);
        }

        var todoCol = await _db.BoardColumns
            .Where(c => c.ProjectId == sprint.ProjectId)
            .OrderBy(c => c.ColumnCategory == ColumnCategory.ToDo ? 0 : 1)
            .ThenBy(c => c.SortOrder)
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Dự án chưa có cột Kanban.");

        var now = DateTime.UtcNow;
        sprint.Status = SprintStatus.Active;
        sprint.StartedAt = now;
        sprint.CommittedPoints = sprintTasks.Sum(t => t.StoryPoints ?? 0m);
        sprint.CompletedPoints = sprintTasks.Where(t => t.Status == WorkTaskStatus.Done).Sum(t => t.StoryPoints ?? 0m);

        decimal order = 0m;
        foreach (var task in sprintTasks)
        {
            if (task.ColumnId is null)
            {
                order += FractionalIndexHelper.Step;
                task.ColumnId = todoCol.Id;
                task.Status = ProjectService.MapCategoryToStatus(todoCol.ColumnCategory);
                task.BoardOrder = order;
            }
        }

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = access.Project.WorkspaceId,
            ProjectId = sprint.ProjectId,
            ActorId = userId,
            ActionType = "SPRINT_STARTED",
            NewValueJson = JsonSerializer.Serialize(new { sprintId = sprint.Id, sprint.Name, sprint.CommittedPoints, taskCount = sprintTasks.Count })
        });

        await _db.SaveChangesAsync(ct);
        await UpsertTodaySnapshotAsync(sprint.Id, ct);

        await _realtime.SendToProjectAsync(sprint.ProjectId, "SprintStarted", new
        {
            sprintId = sprint.Id,
            sprintName = sprint.Name,
            committedPoints = sprint.CommittedPoints
        }, ct);

        var memberIds = await _db.ProjectMembers.AsNoTracking()
            .Where(pm => pm.ProjectId == sprint.ProjectId && pm.UserId != userId)
            .Select(pm => pm.UserId)
            .ToListAsync(ct);

        foreach (var memberId in memberIds)
        {
            await _notifications.NotifyAsync(
                memberId,
                NotificationEventType.Sprint,
                $"Sprint đã bắt đầu: {sprint.Name}",
                $"Sprint '{sprint.Name}' ({sprintTasks.Count} công việc, {sprint.CommittedPoints} điểm) đã được kích hoạt trên Kanban Board.",
                $"/projects/{sprint.ProjectId}/board",
                access.Project.WorkspaceId,
                sprint.ProjectId,
                null,
                ct);
        }

        return MapSprintDto(sprint, sprintTasks.Count, sprintTasks.Count(t => t.Status == WorkTaskStatus.Done));
    }

    public async Task<SprintCompletionPreviewDto> GetCompletionPreviewAsync(Guid userId, Guid sprintId, CancellationToken ct = default)
    {
        var sprint = await _db.Sprints.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sprintId, ct)
                     ?? throw new NotFoundException("Không tìm thấy Sprint.");

        await _permissions.EnsureProjectRoleAsync(userId, sprint.ProjectId, ProjectRole.ProjectManager, requireWrite: false, ct);

        var tasks = await TaskService.QueryTaskSummariesAsync(
            _db,
            _db.Tasks.AsNoTracking().Where(t => t.SprintId == sprintId && t.Status != WorkTaskStatus.Cancelled),
            ct);

        var doneTasks = tasks.Where(t => t.Status == WorkTaskStatus.Done).ToList();
        var incompleteTasks = tasks.Where(t => t.Status != WorkTaskStatus.Done).ToList();

        var plannedSprints = await _db.Sprints.AsNoTracking()
            .Where(s => s.ProjectId == sprint.ProjectId && s.Status == SprintStatus.Planned)
            .OrderBy(s => s.StartDate)
            .ToListAsync(ct);

        return new SprintCompletionPreviewDto(
            sprint.Id,
            sprint.Name,
            doneTasks.Count,
            doneTasks.Sum(t => t.StoryPoints ?? 0m),
            incompleteTasks.Count,
            incompleteTasks.Sum(t => t.StoryPoints ?? 0m),
            incompleteTasks,
            plannedSprints.Select(s => MapSprintDto(s, 0, 0)).ToList());
    }

    public async Task<CompleteSprintResultDto> CompleteSprintAsync(Guid userId, Guid sprintId, CompleteSprintRequest req, CancellationToken ct = default)
    {
        var sprint = await _db.Sprints.FirstOrDefaultAsync(s => s.Id == sprintId, ct)
                     ?? throw new NotFoundException("Không tìm thấy Sprint.");

        var access = await _permissions.EnsureProjectRoleAsync(userId, sprint.ProjectId, ProjectRole.ProjectManager, requireWrite: true, ct);

        if (sprint.Status != SprintStatus.Active)
            throw new ConflictException("Chỉ có thể hoàn tất Sprint đang ở trạng thái Active.");

        var sprintTasks = await _db.Tasks
            .Where(t => t.SprintId == sprintId && t.Status != WorkTaskStatus.Cancelled)
            .ToListAsync(ct);

        var doneTasks = sprintTasks.Where(t => t.Status == WorkTaskStatus.Done).ToList();
        var incompleteTasks = sprintTasks.Where(t => t.Status != WorkTaskStatus.Done).ToList();

        // BR-06: Must specify carry-over target if incomplete tasks remain
        Sprint? targetSprint = null;
        string? normalizedAction = req.CarryOverAction?.Trim();

        if (incompleteTasks.Count > 0)
        {
            if (string.IsNullOrWhiteSpace(normalizedAction))
            {
                throw new ValidationAppException(
                    $"Còn {incompleteTasks.Count} công việc chưa hoàn thành. Vui lòng chọn đích chuyển tiếp (MoveToBacklog | MoveToSprint | CreateNewSprint) theo BR-06.",
                    ErrorCodes.CarryOverTargetRequired);
            }

            if (string.Equals(normalizedAction, "MoveToSprint", StringComparison.OrdinalIgnoreCase))
            {
                if (!req.TargetSprintId.HasValue)
                    throw new ValidationAppException("Vui lòng chọn targetSprintId để chuyển tiếp công việc.", ErrorCodes.CarryOverTargetRequired);

                targetSprint = await _db.Sprints.FirstOrDefaultAsync(
                    s => s.Id == req.TargetSprintId.Value && s.ProjectId == sprint.ProjectId && s.Status == SprintStatus.Planned, ct)
                    ?? throw new NotFoundException("Sprint đích (Planned) không tồn tại.");
            }
            else if (string.Equals(normalizedAction, "CreateNewSprint", StringComparison.OrdinalIgnoreCase))
            {
                if (req.NewSprint is null || string.IsNullOrWhiteSpace(req.NewSprint.Name) || req.NewSprint.EndDate <= req.NewSprint.StartDate)
                {
                    throw new ValidationAppException("Thông tin Sprint mới không hợp lệ (EndDate > StartDate).", ErrorCodes.CarryOverTargetRequired);
                }
            }
            else if (!string.Equals(normalizedAction, "MoveToBacklog", StringComparison.OrdinalIgnoreCase))
            {
                throw new ValidationAppException("CarryOverAction không hợp lệ. Chỉ chấp nhận MoveToBacklog, MoveToSprint hoặc CreateNewSprint.", ErrorCodes.CarryOverTargetRequired);
            }
        }

        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(now);
        var stoppedTimers = new List<(Guid UserId, Guid TaskId)>();

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        if (incompleteTasks.Count > 0 && string.Equals(normalizedAction, "CreateNewSprint", StringComparison.OrdinalIgnoreCase))
        {
            targetSprint = new Sprint
            {
                ProjectId = sprint.ProjectId,
                Name = req.NewSprint!.Name.Trim(),
                Goal = req.NewSprint.Goal?.Trim(),
                Status = SprintStatus.Planned,
                StartDate = req.NewSprint.StartDate,
                EndDate = req.NewSprint.EndDate,
                CreatedById = userId,
                CreatedAt = now,
                UpdatedAt = now
            };
            _db.Sprints.Add(targetSprint);
            await _db.SaveChangesAsync(ct);
        }

        // Lock Done tasks and their TimeLogs (BR-06) + stop any running timers on Done tasks
        var doneTaskIds = doneTasks.Select(t => t.Id).ToList();
        foreach (var task in doneTasks)
        {
            task.IsLocked = true;
        }

        if (doneTaskIds.Count > 0)
        {
            await _db.TimeLogs
                .Where(tl => doneTaskIds.Contains(tl.TaskId))
                .ExecuteUpdateAsync(s => s.SetProperty(tl => tl.IsLocked, true), ct);

            var timersOnDone = await _db.ActiveTimers
                .Where(at => doneTaskIds.Contains(at.TaskId))
                .ToListAsync(ct);

            foreach (var timer in timersOnDone)
            {
                var elapsed = timer.IsPaused ? 0 : (int)Math.Max(0, (now - timer.StartedAt).TotalSeconds);
                var totalMinutes = Math.Max(1, (int)Math.Ceiling((timer.AccumulatedSeconds + elapsed) / 60.0));
                _db.TimeLogs.Add(new TimeLog
                {
                    TaskId = timer.TaskId,
                    SprintId = sprint.Id,
                    UserId = timer.UserId,
                    WorkDate = today,
                    DurationMinutes = totalMinutes,
                    Description = string.IsNullOrWhiteSpace(timer.Note) ? "Tự động chốt khi đóng Sprint" : timer.Note,
                    Source = TimeLogSource.WorkTimer,
                    IsLocked = true,
                    CreatedAt = now,
                    UpdatedAt = now
                });
                var targetDoneTask = doneTasks.First(t => t.Id == timer.TaskId);
                targetDoneTask.TotalLoggedMinutes += totalMinutes;
                stoppedTimers.Add((timer.UserId, timer.TaskId));
                _db.ActiveTimers.Remove(timer);
            }
        }

        // Carry-over incomplete tasks
        var carriedIds = new List<Guid>();
        foreach (var task in incompleteTasks)
        {
            carriedIds.Add(task.Id);
            if (targetSprint is not null)
            {
                task.SprintId = targetSprint.Id;
                task.ColumnId = null;
                task.Status = WorkTaskStatus.Backlog;
                task.BoardOrder = 0m;
            }
            else
            {
                task.SprintId = null;
                task.ColumnId = null;
                task.Status = WorkTaskStatus.Backlog;
                task.BoardOrder = 0m;
            }

            _db.ActivityLogs.Add(new ActivityLog
            {
                WorkspaceId = access.Project.WorkspaceId,
                ProjectId = sprint.ProjectId,
                TaskId = task.Id,
                ActorId = userId,
                ActionType = "TASK_CARRIED_OVER",
                OldValueJson = JsonSerializer.Serialize(new { sprintId = sprint.Id, sprintName = sprint.Name }),
                NewValueJson = JsonSerializer.Serialize(new { action = normalizedAction, targetSprintId = targetSprint?.Id, targetSprintName = targetSprint?.Name ?? "Product Backlog" })
            });
        }

        sprint.Status = SprintStatus.Completed;
        sprint.CompletedAt = now;
        sprint.CompletedPoints = doneTasks.Sum(t => t.StoryPoints ?? 0m);

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = access.Project.WorkspaceId,
            ProjectId = sprint.ProjectId,
            ActorId = userId,
            ActionType = "SPRINT_COMPLETED",
            NewValueJson = JsonSerializer.Serialize(new
            {
                sprintId = sprint.Id,
                sprint.Name,
                sprint.CompletedPoints,
                doneCount = doneTasks.Count,
                carriedOverCount = incompleteTasks.Count,
                carryOverAction = normalizedAction,
                targetSprintId = targetSprint?.Id
            })
        });

        await _db.SaveChangesAsync(ct);

        // Record final snapshot
        var finalSnapshot = await _db.SprintDailySnapshots.FirstOrDefaultAsync(s => s.SprintId == sprint.Id && s.SnapshotDate == today, ct);
        if (finalSnapshot is null)
        {
            finalSnapshot = new SprintDailySnapshot { SprintId = sprint.Id, SnapshotDate = today };
            _db.SprintDailySnapshots.Add(finalSnapshot);
        }
        finalSnapshot.RemainingPoints = incompleteTasks.Sum(t => t.StoryPoints ?? 0m);
        finalSnapshot.CompletedPoints = sprint.CompletedPoints;
        finalSnapshot.RemainingTasks = incompleteTasks.Count;
        finalSnapshot.CompletedTasks = doneTasks.Count;
        finalSnapshot.RemainingEstimateHours = incompleteTasks.Sum(t => t.EstimateHours ?? 0m);
        await _db.SaveChangesAsync(ct);

        await tx.CommitAsync(ct);

        foreach (var (stoppedUserId, _) in stoppedTimers)
        {
            await _realtime.SendToUserAsync(stoppedUserId, "TimerStateSynced", new { state = "Stopped", activeTimer = (object?)null }, ct);
        }

        await _realtime.SendToProjectAsync(sprint.ProjectId, "SprintCompleted", new
        {
            sprintId = sprint.Id,
            completedPoints = sprint.CompletedPoints,
            carriedOverTaskIds = carriedIds,
            target = targetSprint?.Name ?? "Product Backlog"
        }, ct);

        return new CompleteSprintResultDto(
            MapSprintDto(sprint, doneTasks.Count, doneTasks.Count),
            doneTasks.Count,
            incompleteTasks.Count,
            normalizedAction,
            targetSprint?.Id,
            targetSprint?.Name ?? (incompleteTasks.Count > 0 ? "Product Backlog" : null));
    }

    public async Task UpsertTodaySnapshotAsync(Guid sprintId, CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var tasks = await _db.Tasks.AsNoTracking()
            .Where(t => t.SprintId == sprintId && t.Status != WorkTaskStatus.Cancelled)
            .ToListAsync(ct);

        var done = tasks.Where(t => t.Status == WorkTaskStatus.Done).ToList();
        var rem = tasks.Where(t => t.Status != WorkTaskStatus.Done).ToList();

        var snap = await _db.SprintDailySnapshots
            .FirstOrDefaultAsync(s => s.SprintId == sprintId && s.SnapshotDate == today, ct);

        if (snap is null)
        {
            snap = new SprintDailySnapshot { SprintId = sprintId, SnapshotDate = today };
            _db.SprintDailySnapshots.Add(snap);
        }

        snap.RemainingPoints = rem.Sum(t => t.StoryPoints ?? 0m);
        snap.CompletedPoints = done.Sum(t => t.StoryPoints ?? 0m);
        snap.RemainingTasks = rem.Count;
        snap.CompletedTasks = done.Count;
        snap.RemainingEstimateHours = rem.Sum(t => t.EstimateHours ?? 0m);

        var sprint = await _db.Sprints.FirstOrDefaultAsync(s => s.Id == sprintId, ct);
        if (sprint is not null)
        {
            sprint.CompletedPoints = snap.CompletedPoints;
        }

        await _db.SaveChangesAsync(ct);
    }

    public static SprintDto MapSprintDto(Sprint s, int totalTasks, int doneTasks) => new(
        s.Id, s.ProjectId, s.Name, s.Goal, s.Status,
        s.StartDate, s.EndDate, s.StartedAt, s.CompletedAt,
        s.CommittedPoints, s.CompletedPoints, totalTasks, doneTasks, s.CreatedAt);
}
