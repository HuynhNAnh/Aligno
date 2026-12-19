using System.Data;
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
using Microsoft.EntityFrameworkCore.Storage;

namespace Aligno.Infrastructure.Services;

public class TaskService
{
    private readonly AlignoDbContext _db;
    private readonly IPermissionService _permissions;
    private readonly IRealtimeNotifier _realtime;
    private readonly INotificationDispatcher _notifications;
    private readonly SprintService _sprintService;

    public TaskService(
        AlignoDbContext db,
        IPermissionService permissions,
        IRealtimeNotifier realtime,
        INotificationDispatcher notifications,
        SprintService sprintService)
    {
        _db = db;
        _permissions = permissions;
        _realtime = realtime;
        _notifications = notifications;
        _sprintService = sprintService;
    }

    public async Task<KanbanBoardDto> GetKanbanBoardAsync(
        Guid userId,
        Guid projectId,
        Guid? assigneeId = null,
        TaskPriority? priority = null,
        TaskType? taskType = null,
        Guid? labelId = null,
        string? search = null,
        CancellationToken ct = default)
    {
        var access = await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.Viewer, requireWrite: false, ct);

        var columns = await _db.BoardColumns.AsNoTracking()
            .Where(c => c.ProjectId == projectId)
            .OrderBy(c => c.SortOrder)
            .Select(c => new BoardColumnDto(c.Id, c.ProjectId, c.Name, c.ColumnCategory, c.IsSystemColumn, c.WipLimit, c.ColorHex, c.SortOrder))
            .ToListAsync(ct);

        var activeSprint = await _db.Sprints.AsNoTracking()
            .FirstOrDefaultAsync(s => s.ProjectId == projectId && s.Status == SprintStatus.Active, ct);

        // Always show all active tasks on the Kanban board (even when no Active Sprint exists yet)
        // so PM can immediately track newly created tasks and review submitted items -> Done.
        var query = _db.Tasks.AsNoTracking()
            .Where(t => t.ProjectId == projectId && t.Status != WorkTaskStatus.Cancelled);

        if (activeSprint is not null)
        {
            query = query.Where(t => t.SprintId == activeSprint.Id || t.SprintId == null);
        }
        else
        {
            query = query.Where(t => t.SprintId == null || t.Sprint!.Status != SprintStatus.Completed);
        }

        if (assigneeId.HasValue) query = query.Where(t => t.AssigneeId == assigneeId.Value);
        if (priority.HasValue) query = query.Where(t => t.Priority == priority.Value);
        if (taskType.HasValue) query = query.Where(t => t.TaskType == taskType.Value);
        if (labelId.HasValue) query = query.Where(t => t.TaskLabels.Any(tl => tl.LabelId == labelId.Value));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(t => EF.Functions.ILike(t.Title, pattern) || EF.Functions.ILike(t.TaskCode, pattern));
        }

        var boardTasks = await QueryTaskSummariesAsync(_db, query, ct);

        SprintDto? activeSprintDto = null;
        if (activeSprint is not null)
        {
            var allActiveCount = await _db.Tasks.AsNoTracking().CountAsync(t => t.SprintId == activeSprint.Id && t.Status != WorkTaskStatus.Cancelled, ct);
            var doneActiveCount = await _db.Tasks.AsNoTracking().CountAsync(t => t.SprintId == activeSprint.Id && t.Status == WorkTaskStatus.Done, ct);
            activeSprintDto = SprintService.MapSprintDto(activeSprint, allActiveCount, doneActiveCount);
        }

        // Resolve fallback column for any legacy task whose ColumnId is still null
        var firstColId = columns.FirstOrDefault()?.Id;
        Guid? ResolveColumnId(TaskSummaryDto t)
        {
            if (t.ColumnId.HasValue && columns.Any(c => c.Id == t.ColumnId.Value)) return t.ColumnId.Value;
            var targetCat = t.Status switch
            {
                WorkTaskStatus.InProgress => ColumnCategory.InProgress,
                WorkTaskStatus.InReview => ColumnCategory.InReview,
                WorkTaskStatus.Done => ColumnCategory.Done,
                WorkTaskStatus.Blocked => ColumnCategory.Blocked,
                _ => ColumnCategory.ToDo
            };
            return columns.FirstOrDefault(c => c.ColumnCategory == targetCat)?.Id
                   ?? columns.FirstOrDefault(c => c.ColumnCategory == ColumnCategory.ToDo)?.Id
                   ?? firstColId;
        }

        var boardColumns = columns.Select(col => new BoardColumnWithTasksDto(
            col,
            boardTasks.Where(t => ResolveColumnId(t) == col.Id).OrderBy(t => t.BoardOrder).ThenBy(t => t.CreatedAt).ToList()
        )).ToList();

        return new KanbanBoardDto(
            access.Project.Id,
            access.Project.Name,
            access.Project.ProjectKey,
            access.EffectiveProjectRole,
            access.Project.Status == ProjectStatus.Archived,
            activeSprintDto,
            boardColumns);
    }

    public async Task<PagedResult<TaskSummaryDto>> GetProjectTasksAsync(
        Guid userId,
        Guid projectId,
        Guid? sprintId = null,
        WorkTaskStatus? status = null,
        Guid? assigneeId = null,
        TaskPriority? priority = null,
        TaskType? taskType = null,
        Guid? labelId = null,
        DateTime? dueFrom = null,
        DateTime? dueTo = null,
        bool? overdueOnly = null,
        string? search = null,
        int page = 1,
        int pageSize = 50,
        CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.Viewer, requireWrite: false, ct);

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var query = _db.Tasks.AsNoTracking().Where(t => t.ProjectId == projectId);

        if (sprintId.HasValue) query = query.Where(t => t.SprintId == sprintId.Value);
        if (status.HasValue) query = query.Where(t => t.Status == status.Value);
        if (assigneeId.HasValue) query = query.Where(t => t.AssigneeId == assigneeId.Value);
        if (priority.HasValue) query = query.Where(t => t.Priority == priority.Value);
        if (taskType.HasValue) query = query.Where(t => t.TaskType == taskType.Value);
        if (labelId.HasValue) query = query.Where(t => t.TaskLabels.Any(tl => tl.LabelId == labelId.Value));
        if (dueFrom.HasValue)
        {
            var utcFrom = dueFrom.Value.Kind == DateTimeKind.Utc ? dueFrom.Value : DateTime.SpecifyKind(dueFrom.Value, DateTimeKind.Utc);
            query = query.Where(t => t.DueDate >= utcFrom);
        }
        if (dueTo.HasValue)
        {
            var utcTo = dueTo.Value.Kind == DateTimeKind.Utc ? dueTo.Value : DateTime.SpecifyKind(dueTo.Value, DateTimeKind.Utc);
            query = query.Where(t => t.DueDate <= utcTo);
        }
        if (overdueOnly == true)
        {
            var now = DateTime.UtcNow;
            query = query.Where(t => t.DueDate != null && t.DueDate < now && t.Status != WorkTaskStatus.Done && t.Status != WorkTaskStatus.Cancelled);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(t =>
                EF.Functions.ILike(t.Title, pattern) ||
                EF.Functions.ILike(t.TaskCode, pattern) ||
                (t.Description != null && EF.Functions.ILike(t.Description, pattern)));
        }

        var total = await query.CountAsync(ct);
        var pagedQuery = query
            .OrderByDescending(t => t.UpdatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize);

        var items = await QueryTaskSummariesAsync(_db, pagedQuery, ct);
        return PagedResult<TaskSummaryDto>.Create(items, total, page, pageSize);
    }

    public async Task<TaskDetailDto> CreateTaskAsync(Guid userId, Guid projectId, CreateTaskRequest req, CancellationToken ct = default)
    {
        var access = await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.TeamMember, requireWrite: true, ct);

        if (req.AssigneeId.HasValue)
        {
            await ValidateAssigneeAsync(access.Project, req.AssigneeId.Value, ct);
        }

        Sprint? sprint = null;
        if (req.SprintId.HasValue)
        {
            sprint = await _db.Sprints.FirstOrDefaultAsync(s => s.Id == req.SprintId.Value && s.ProjectId == projectId, ct)
                     ?? throw new NotFoundException("Không tìm thấy Sprint trong dự án.");
            if (sprint.Status == SprintStatus.Completed)
                throw new ForbiddenException("Không thể tạo công việc trong Sprint đã hoàn tất.", ErrorCodes.TaskLocked);
        }
        else
        {
            // Automatically attach to the project's Active Sprint if one is running
            sprint = await _db.Sprints.FirstOrDefaultAsync(s => s.ProjectId == projectId && s.Status == SprintStatus.Active, ct);
        }

        // Always place newly created tasks on the Kanban Board immediately (default: To Do column)
        // so PM can track every task from creation and review it through to Done.
        BoardColumn? column;
        if (req.ColumnId.HasValue)
        {
            column = await _db.BoardColumns.FirstOrDefaultAsync(c => c.Id == req.ColumnId.Value && c.ProjectId == projectId, ct)
                     ?? throw new NotFoundException("Không tìm thấy cột Kanban.");
            if (column.ColumnCategory == ColumnCategory.Done && !access.IsPmOrAbove)
                throw new ForbiddenException("Thành viên không được tạo công việc trực tiếp ở cột Done (BR-04).", ErrorCodes.ReviewRequired);
        }
        else
        {
            column = await _db.BoardColumns
                .Where(c => c.ProjectId == projectId)
                .OrderBy(c => c.ColumnCategory == ColumnCategory.ToDo ? 0 : 1)
                .ThenBy(c => c.SortOrder)
                .FirstOrDefaultAsync(ct);
        }
        WorkTaskStatus initialStatus = column is not null
            ? ProjectService.MapCategoryToStatus(column.ColumnCategory)
            : WorkTaskStatus.ToDo;

        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        // Atomic TaskSequence increment to guarantee unique TaskCode under concurrency (PostgreSQL RETURNING)
        int nextSeq;
        await using (var cmd = _db.Database.GetDbConnection().CreateCommand())
        {
            cmd.Transaction = tx.GetDbTransaction();
            cmd.CommandText = """UPDATE "Projects" SET "TaskSequence" = "TaskSequence" + 1 WHERE "Id" = @projectId RETURNING "TaskSequence";""";
            var param = cmd.CreateParameter();
            param.ParameterName = "@projectId";
            param.Value = projectId;
            cmd.Parameters.Add(param);
            var scalar = await cmd.ExecuteScalarAsync(ct);
            nextSeq = Convert.ToInt32(scalar);
        }
        var taskCode = $"{access.Project.ProjectKey}-{nextSeq}";

        var maxRank = await _db.Tasks
            .Where(t => t.ProjectId == projectId && t.SprintId == req.SprintId)
            .Select(t => (decimal?)t.BacklogRank)
            .MaxAsync(ct) ?? 0m;

        var maxBoardOrder = column is not null
            ? (await _db.Tasks.Where(t => t.ProjectId == projectId && t.ColumnId == column.Id)
                .Select(t => (decimal?)t.BoardOrder).MaxAsync(ct) ?? 0m) + FractionalIndexHelper.Step
            : 0m;

        var now = DateTime.UtcNow;
        var task = new WorkTask
        {
            ProjectId = projectId,
            SprintId = sprint?.Id,
            ColumnId = column?.Id,
            TaskCode = taskCode,
            Title = req.Title.Trim(),
            Description = req.Description,
            TaskType = req.TaskType,
            Priority = req.Priority,
            Status = initialStatus,
            StoryPoints = req.StoryPoints,
            EstimateHours = req.EstimateHours,
            BacklogRank = maxRank + FractionalIndexHelper.Step,
            BoardOrder = maxBoardOrder,
            AssigneeId = req.AssigneeId,
            ReporterId = userId,
            StartDate = req.StartDate,
            DueDate = req.DueDate,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.Tasks.Add(task);

        if (req.LabelIds is { Count: > 0 })
        {
            var validLabelIds = await _db.Labels.AsNoTracking()
                .Where(l => l.ProjectId == projectId && req.LabelIds.Contains(l.Id))
                .Select(l => l.Id)
                .ToListAsync(ct);

            foreach (var lid in validLabelIds)
            {
                _db.TaskLabels.Add(new TaskLabel { Task = task, LabelId = lid });
            }
        }

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = access.Project.WorkspaceId,
            ProjectId = projectId,
            Task = task,
            ActorId = userId,
            ActionType = "TASK_CREATED",
            NewValueJson = JsonSerializer.Serialize(new { task.TaskCode, task.Title, task.Priority, task.AssigneeId })
        });

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        if (sprint?.Status == SprintStatus.Active)
        {
            await _sprintService.UpsertTodaySnapshotAsync(sprint.Id, ct);
        }

        var detail = await GetTaskDetailAsync(userId, task.Id, ct);
        var summary = (await QueryTaskSummariesAsync(_db, _db.Tasks.AsNoTracking().Where(t => t.Id == task.Id), ct)).First();

        await _realtime.SendToProjectAsync(projectId, "TaskCreated", new
        {
            taskSummary = summary,
            sprintId = task.SprintId,
            columnId = task.ColumnId,
            actor = detail.Reporter
        }, ct);

        if (req.AssigneeId.HasValue && req.AssigneeId.Value != userId)
        {
            await _notifications.NotifyAsync(
                req.AssigneeId.Value,
                NotificationEventType.TaskAssigned,
                $"Bạn được giao công việc {task.TaskCode}",
                $"{detail.Reporter.FullName} đã giao cho bạn: {task.Title}",
                $"/projects/{projectId}/tasks/{task.Id}",
                access.Project.WorkspaceId,
                projectId,
                task.Id,
                ct);
        }

        return detail;
    }

    public async Task<TaskDetailDto> GetTaskDetailAsync(Guid userId, Guid taskId, CancellationToken ct = default)
    {
        var task = await _db.Tasks.AsNoTracking()
            .Include(t => t.Project)
            .Include(t => t.Sprint)
            .Include(t => t.Column)
            .Include(t => t.Assignee)
            .Include(t => t.Reporter)
            .Include(t => t.ReviewedBy)
            .Include(t => t.TaskLabels).ThenInclude(tl => tl.Label)
            .Include(t => t.Subtasks).ThenInclude(s => s.Assignee)
            .Include(t => t.Reviews).ThenInclude(r => r.SubmittedBy)
            .Include(t => t.Reviews).ThenInclude(r => r.Reviewer)
            .Include(t => t.Dependencies).ThenInclude(d => d.DependsOnTask)
            .FirstOrDefaultAsync(t => t.Id == taskId, ct)
            ?? throw new NotFoundException("Không tìm thấy công việc.");

        var access = await _permissions.EnsureProjectRoleAsync(userId, task.ProjectId, ProjectRole.Viewer, requireWrite: false, ct);

        return MapTaskDetail(task, access.EffectiveProjectRole);
    }

    public async Task<TaskDetailDto> UpdateTaskAsync(Guid userId, Guid taskId, UpdateTaskRequest req, CancellationToken ct = default)
    {
        var task = await _db.Tasks
            .Include(t => t.TaskLabels)
            .FirstOrDefaultAsync(t => t.Id == taskId, ct)
            ?? throw new NotFoundException("Không tìm thấy công việc.");

        var access = await _permissions.EnsureProjectRoleAsync(userId, task.ProjectId, ProjectRole.TeamMember, requireWrite: true, ct);

        if (task.IsLocked)
            throw new ForbiddenException("Công việc thuộc Sprint đã hoàn tất và đã bị khóa chỉnh sửa (BR-06).", ErrorCodes.TaskLocked);

        ApplyRowVersionCheck(task, req.RowVersion);

        if (req.AssigneeId.HasValue && req.AssigneeId != task.AssigneeId)
        {
            await ValidateAssigneeAsync(access.Project, req.AssigneeId.Value, ct);
        }

        var oldAssignee = task.AssigneeId;
        task.Title = req.Title.Trim();
        task.Description = req.Description;
        task.TaskType = req.TaskType;
        task.Priority = req.Priority;
        task.StoryPoints = req.StoryPoints;
        task.EstimateHours = req.EstimateHours;
        task.AssigneeId = req.AssigneeId;
        task.StartDate = req.StartDate;
        task.DueDate = req.DueDate;

        if (req.LabelIds is not null)
        {
            _db.TaskLabels.RemoveRange(task.TaskLabels);
            var validLabels = await _db.Labels.AsNoTracking()
                .Where(l => l.ProjectId == task.ProjectId && req.LabelIds.Contains(l.Id))
                .Select(l => l.Id)
                .ToListAsync(ct);

            foreach (var lid in validLabels)
            {
                _db.TaskLabels.Add(new TaskLabel { TaskId = task.Id, LabelId = lid });
            }
        }

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = access.Project.WorkspaceId,
            ProjectId = task.ProjectId,
            TaskId = task.Id,
            ActorId = userId,
            ActionType = "TASK_UPDATED",
            NewValueJson = JsonSerializer.Serialize(new { task.Title, task.Priority, task.StoryPoints, task.EstimateHours, task.AssigneeId, task.DueDate })
        });

        await SaveWithConcurrencySnapshotAsync(task.Id, userId, ct);

        var detail = await GetTaskDetailAsync(userId, task.Id, ct);
        var actor = await GetUserChipAsync(userId, ct);

        await _realtime.SendToProjectAsync(task.ProjectId, "TaskUpdated", new
        {
            taskId = task.Id,
            changedFields = new { detail.Title, detail.Priority, detail.TaskType, detail.StoryPoints, detail.EstimateHours, detail.Assignee, detail.DueDate, detail.Labels },
            rowVersion = detail.RowVersion,
            actor
        }, ct);

        if (req.AssigneeId.HasValue && req.AssigneeId != oldAssignee && req.AssigneeId.Value != userId)
        {
            await _notifications.NotifyAsync(
                req.AssigneeId.Value,
                NotificationEventType.TaskAssigned,
                $"Bạn được giao công việc {task.TaskCode}",
                $"{actor.FullName} đã phân công cho bạn: {task.Title}",
                $"/projects/{task.ProjectId}/tasks/{task.Id}",
                access.Project.WorkspaceId,
                task.ProjectId,
                task.Id,
                ct);
        }

        return detail;
    }

    public async Task<TaskDetailDto> UpdateAssigneeAsync(Guid userId, Guid taskId, UpdateAssigneeRequest req, CancellationToken ct = default)
    {
        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId, ct)
                   ?? throw new NotFoundException("Không tìm thấy công việc.");

        var access = await _permissions.EnsureProjectRoleAsync(userId, task.ProjectId, ProjectRole.TeamMember, requireWrite: true, ct);

        if (task.IsLocked)
            throw new ForbiddenException("Công việc đã bị khóa chỉnh sửa (BR-06).", ErrorCodes.TaskLocked);

        ApplyRowVersionCheck(task, req.RowVersion);

        if (req.AssigneeId.HasValue)
        {
            await ValidateAssigneeAsync(access.Project, req.AssigneeId.Value, ct);
        }

        var oldAssignee = task.AssigneeId;
        task.AssigneeId = req.AssigneeId;

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = access.Project.WorkspaceId,
            ProjectId = task.ProjectId,
            TaskId = task.Id,
            ActorId = userId,
            ActionType = "TASK_ASSIGNEE_CHANGED",
            OldValueJson = JsonSerializer.Serialize(new { assigneeId = oldAssignee }),
            NewValueJson = JsonSerializer.Serialize(new { assigneeId = req.AssigneeId })
        });

        await SaveWithConcurrencySnapshotAsync(task.Id, userId, ct);

        var detail = await GetTaskDetailAsync(userId, task.Id, ct);
        var actor = await GetUserChipAsync(userId, ct);

        await _realtime.SendToProjectAsync(task.ProjectId, "TaskUpdated", new
        {
            taskId = task.Id,
            changedFields = new { assignee = detail.Assignee },
            rowVersion = detail.RowVersion,
            actor
        }, ct);

        if (req.AssigneeId.HasValue && req.AssigneeId != oldAssignee && req.AssigneeId.Value != userId)
        {
            await _notifications.NotifyAsync(
                req.AssigneeId.Value,
                NotificationEventType.TaskAssigned,
                $"Bạn được giao công việc {task.TaskCode}",
                $"{actor.FullName} đã phân công cho bạn: {task.Title}",
                $"/projects/{task.ProjectId}/tasks/{task.Id}",
                access.Project.WorkspaceId,
                task.ProjectId,
                task.Id,
                ct);
        }

        return detail;
    }

    public async Task DeleteTaskAsync(Guid userId, Guid taskId, CancellationToken ct = default)
    {
        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId, ct)
                   ?? throw new NotFoundException("Không tìm thấy công việc.");

        var access = await _permissions.EnsureProjectRoleAsync(userId, task.ProjectId, ProjectRole.ProjectManager, requireWrite: true, ct);

        if (task.IsLocked)
            throw new ForbiddenException("Không thể xóa công việc đã hoàn tất trong Sprint đã đóng (BR-06).", ErrorCodes.TaskLocked);

        task.IsDeleted = true;
        task.DeletedAt = DateTime.UtcNow;

        await _db.ActiveTimers.Where(at => at.TaskId == taskId).ExecuteDeleteAsync(ct);

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = access.Project.WorkspaceId,
            ProjectId = task.ProjectId,
            TaskId = task.Id,
            ActorId = userId,
            ActionType = "TASK_DELETED",
            OldValueJson = JsonSerializer.Serialize(new { task.TaskCode, task.Title })
        });

        await _db.SaveChangesAsync(ct);

        if (task.SprintId.HasValue)
        {
            await _sprintService.UpsertTodaySnapshotAsync(task.SprintId.Value, ct);
        }

        var actor = await GetUserChipAsync(userId, ct);
        await _realtime.SendToProjectAsync(task.ProjectId, "TaskDeleted", new { taskId = task.Id, actor }, ct);
    }

    public async Task<MoveTaskResultDto> MoveTaskAsync(Guid userId, Guid taskId, MoveTaskRequest req, CancellationToken ct = default)
    {
        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId, ct)
                   ?? throw new NotFoundException("Không tìm thấy công việc.");

        var access = await _permissions.EnsureProjectRoleAsync(userId, task.ProjectId, ProjectRole.TeamMember, requireWrite: true, ct);

        if (task.IsLocked)
            throw new ForbiddenException("Công việc thuộc Sprint đã đóng, không thể di chuyển (BR-06).", ErrorCodes.TaskLocked);

        ApplyRowVersionCheck(task, req.RowVersion);

        var targetCol = await _db.BoardColumns.FirstOrDefaultAsync(c => c.Id == req.TargetColumnId && c.ProjectId == task.ProjectId, ct)
                        ?? throw new NotFoundException("Không tìm thấy cột đích trên Kanban Board.");

        // BR-04: Team Member is STRICTLY FORBIDDEN from moving directly to Done
        if (targetCol.ColumnCategory == ColumnCategory.Done && !access.IsPmOrAbove)
        {
            throw new ForbiddenException(
                "Thành viên không được chuyển trực tiếp công việc sang Done. Vui lòng chuyển sang In Review để PM kiểm duyệt (BR-04).",
                ErrorCodes.ReviewRequired);
        }

        // Also disallow moving directly from non-InReview to Done even for PM unless approving from InReview,
        // or allow PM dragging from InReview -> Done seamlessly as an Approve action!
        if (targetCol.ColumnCategory == ColumnCategory.Done && task.Status != WorkTaskStatus.InReview && task.Status != WorkTaskStatus.Done)
        {
            throw new ForbiddenException(
                "Công việc cần đi qua trạng thái In Review trước khi được PM phê duyệt sang Done (BR-04).",
                ErrorCodes.ReviewRequired);
        }

        var fromColumnId = task.ColumnId;
        var oldStatus = task.Status;
        var newStatus = ProjectService.MapCategoryToStatus(targetCol.ColumnCategory);

        decimal newOrder;
        bool needsRebalance = false;
        if (req.NewBoardOrder.HasValue)
        {
            newOrder = Math.Round(req.NewBoardOrder.Value, 6);
        }
        else
        {
            decimal? prevOrder = req.PrevTaskId.HasValue
                ? await _db.Tasks.AsNoTracking().Where(t => t.Id == req.PrevTaskId.Value).Select(t => (decimal?)t.BoardOrder).FirstOrDefaultAsync(ct)
                : null;
            decimal? nextOrder = req.NextTaskId.HasValue
                ? await _db.Tasks.AsNoTracking().Where(t => t.Id == req.NextTaskId.Value).Select(t => (decimal?)t.BoardOrder).FirstOrDefaultAsync(ct)
                : null;

            if (prevOrder is null && nextOrder is null)
            {
                var max = await _db.Tasks.AsNoTracking()
                    .Where(t => t.ProjectId == task.ProjectId && t.SprintId == task.SprintId && t.ColumnId == targetCol.Id && t.Id != task.Id)
                    .Select(t => (decimal?)t.BoardOrder)
                    .MaxAsync(ct) ?? 0m;
                newOrder = max + FractionalIndexHelper.Step;
            }
            else
            {
                (newOrder, needsRebalance) = FractionalIndexHelper.ComputePosition(prevOrder, nextOrder);
            }
        }

        var now = DateTime.UtcNow;
        task.ColumnId = targetCol.Id;
        task.Status = newStatus;
        task.BoardOrder = newOrder;

        TaskReview? createdReview = null;
        if (newStatus == WorkTaskStatus.InReview && oldStatus != WorkTaskStatus.InReview)
        {
            task.SubmittedForReviewAt = now;
            createdReview = new TaskReview
            {
                TaskId = task.Id,
                SubmittedById = userId,
                SubmittedAt = now,
                Decision = ReviewDecision.Pending
            };
            _db.TaskReviews.Add(createdReview);
        }
        else if (newStatus == WorkTaskStatus.Done && oldStatus == WorkTaskStatus.InReview)
        {
            task.CompletedAt = now;
            task.ReviewedById = userId;
            task.ReviewedAt = now;
            var pendingReview = await _db.TaskReviews
                .Where(r => r.TaskId == task.Id && r.Decision == ReviewDecision.Pending)
                .OrderByDescending(r => r.SubmittedAt)
                .FirstOrDefaultAsync(ct);
            if (pendingReview is not null)
            {
                pendingReview.ReviewerId = userId;
                pendingReview.Decision = ReviewDecision.Approved;
                pendingReview.ReviewedAt = now;
            }
        }

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = access.Project.WorkspaceId,
            ProjectId = task.ProjectId,
            TaskId = task.Id,
            ActorId = userId,
            ActionType = "TASK_MOVED",
            OldValueJson = JsonSerializer.Serialize(new { columnId = fromColumnId, status = oldStatus.ToString() }),
            NewValueJson = JsonSerializer.Serialize(new { columnId = targetCol.Id, status = newStatus.ToString(), boardOrder = newOrder })
        });

        await SaveWithConcurrencySnapshotAsync(task.Id, userId, ct);

        if (needsRebalance)
        {
            var colTasks = await _db.Tasks
                .Where(t => t.ProjectId == task.ProjectId && t.SprintId == task.SprintId && t.ColumnId == targetCol.Id)
                .OrderBy(t => t.BoardOrder)
                .ThenBy(t => t.UpdatedAt)
                .ToListAsync(ct);

            for (int i = 0; i < colTasks.Count; i++)
            {
                colTasks[i].BoardOrder = (i + 1) * FractionalIndexHelper.Step;
            }
            await _db.SaveChangesAsync(ct);
            newOrder = task.BoardOrder;
        }

        var rowVer = FractionalIndexHelper.ToBase64RowVersion(task.RowVersion);
        var actor = await GetUserChipAsync(userId, ct);

        await _realtime.SendToProjectAsync(task.ProjectId, "TaskMoved", new
        {
            taskId = task.Id,
            fromColumnId,
            toColumnId = targetCol.Id,
            newStatus = newStatus.ToString(),
            newBoardOrder = newOrder,
            rowVersion = rowVer,
            actor
        }, ct);

        if (createdReview is not null)
        {
            await NotifySubmittedReviewAsync(access.Project, task, createdReview.Id, actor, now, rowVer, ct);
        }
        else if (newStatus == WorkTaskStatus.Done && oldStatus == WorkTaskStatus.InReview && task.SprintId.HasValue)
        {
            await _sprintService.UpsertTodaySnapshotAsync(task.SprintId.Value, ct);
        }

        return new MoveTaskResultDto(task.Id, task.ColumnId, task.Status, newOrder, rowVer);
    }

    public async Task<TaskDetailDto> SubmitForReviewAsync(Guid userId, Guid taskId, SubmitReviewRequest? req, CancellationToken ct = default)
    {
        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId, ct)
                   ?? throw new NotFoundException("Không tìm thấy công việc.");

        var access = await _permissions.EnsureProjectRoleAsync(userId, task.ProjectId, ProjectRole.TeamMember, requireWrite: true, ct);

        if (task.IsLocked)
            throw new ForbiddenException("Công việc đã bị khóa (BR-06).", ErrorCodes.TaskLocked);

        if (task.Status is WorkTaskStatus.Done or WorkTaskStatus.Cancelled)
            throw new ValidationAppException("Không thể nộp duyệt công việc đã Done hoặc Cancelled.", ErrorCodes.InvalidStatusTransition);

        ApplyRowVersionCheck(task, req?.RowVersion);

        var inReviewCol = await _db.BoardColumns
            .FirstOrDefaultAsync(c => c.ProjectId == task.ProjectId && c.ColumnCategory == ColumnCategory.InReview, ct)
            ?? throw new NotFoundException("Dự án không tìm thấy cột hệ thống In Review.");

        var maxOrder = await _db.Tasks.AsNoTracking()
            .Where(t => t.ProjectId == task.ProjectId && t.SprintId == task.SprintId && t.ColumnId == inReviewCol.Id)
            .Select(t => (decimal?)t.BoardOrder)
            .MaxAsync(ct) ?? 0m;

        var now = DateTime.UtcNow;
        var oldStatus = task.Status;
        var fromColumnId = task.ColumnId;

        task.ColumnId = inReviewCol.Id;
        task.Status = WorkTaskStatus.InReview;
        task.BoardOrder = maxOrder + FractionalIndexHelper.Step;
        task.SubmittedForReviewAt = now;

        var review = new TaskReview
        {
            TaskId = task.Id,
            SubmittedById = userId,
            SubmittedAt = now,
            Decision = ReviewDecision.Pending,
            ReviewNote = req?.Note?.Trim()
        };
        _db.TaskReviews.Add(review);

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = access.Project.WorkspaceId,
            ProjectId = task.ProjectId,
            TaskId = task.Id,
            ActorId = userId,
            ActionType = "TASK_SUBMITTED_REVIEW",
            OldValueJson = JsonSerializer.Serialize(new { status = oldStatus.ToString(), columnId = fromColumnId }),
            NewValueJson = JsonSerializer.Serialize(new { status = "InReview", columnId = inReviewCol.Id, reviewId = review.Id })
        });

        await SaveWithConcurrencySnapshotAsync(task.Id, userId, ct);

        var detail = await GetTaskDetailAsync(userId, task.Id, ct);
        var actor = await GetUserChipAsync(userId, ct);
        await NotifySubmittedReviewAsync(access.Project, task, review.Id, actor, now, detail.RowVersion, ct);

        return detail;
    }

    public async Task<TaskDetailDto> ApproveReviewAsync(Guid userId, Guid taskId, ApproveReviewRequest? req, CancellationToken ct = default)
    {
        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId, ct)
                   ?? throw new NotFoundException("Không tìm thấy công việc.");

        // BR-04: Only PM or WS Owner/Admin can approve
        var access = await _permissions.EnsureProjectRoleAsync(userId, task.ProjectId, ProjectRole.ProjectManager, requireWrite: true, ct);

        if (task.IsLocked)
            throw new ForbiddenException("Công việc đã bị khóa (BR-06).", ErrorCodes.TaskLocked);

        if (task.Status != WorkTaskStatus.InReview)
            throw new ValidationAppException("Chỉ có thể phê duyệt công việc đang ở trạng thái In Review (BR-04).", ErrorCodes.InvalidStatusTransition);

        ApplyRowVersionCheck(task, req?.RowVersion);

        var doneCol = await _db.BoardColumns
            .FirstOrDefaultAsync(c => c.ProjectId == task.ProjectId && c.ColumnCategory == ColumnCategory.Done, ct)
            ?? throw new NotFoundException("Dự án không tìm thấy cột hệ thống Done.");

        var maxOrder = await _db.Tasks.AsNoTracking()
            .Where(t => t.ProjectId == task.ProjectId && t.SprintId == task.SprintId && t.ColumnId == doneCol.Id)
            .Select(t => (decimal?)t.BoardOrder)
            .MaxAsync(ct) ?? 0m;

        var now = DateTime.UtcNow;
        task.ColumnId = doneCol.Id;
        task.Status = WorkTaskStatus.Done;
        task.BoardOrder = maxOrder + FractionalIndexHelper.Step;
        task.CompletedAt = now;
        task.ReviewedById = userId;
        task.ReviewedAt = now;

        var review = await _db.TaskReviews
            .Where(r => r.TaskId == task.Id && r.Decision == ReviewDecision.Pending)
            .OrderByDescending(r => r.SubmittedAt)
            .FirstOrDefaultAsync(ct);

        if (review is null)
        {
            review = new TaskReview
            {
                TaskId = task.Id,
                SubmittedById = task.AssigneeId ?? task.ReporterId,
                SubmittedAt = task.SubmittedForReviewAt ?? now
            };
            _db.TaskReviews.Add(review);
        }

        review.ReviewerId = userId;
        review.Decision = ReviewDecision.Approved;
        review.ReviewNote = string.IsNullOrWhiteSpace(req?.ReviewNote) ? review.ReviewNote : req!.ReviewNote.Trim();
        review.ReviewedAt = now;

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = access.Project.WorkspaceId,
            ProjectId = task.ProjectId,
            TaskId = task.Id,
            ActorId = userId,
            ActionType = "TASK_APPROVED",
            OldValueJson = "{\"status\":\"InReview\"}",
            NewValueJson = JsonSerializer.Serialize(new { status = "Done", review.ReviewNote, completedAt = now })
        });

        await SaveWithConcurrencySnapshotAsync(task.Id, userId, ct);

        object? sprintProgress = null;
        if (task.SprintId.HasValue)
        {
            await _sprintService.UpsertTodaySnapshotAsync(task.SprintId.Value, ct);
            var total = await _db.Tasks.AsNoTracking().CountAsync(t => t.SprintId == task.SprintId && t.Status != WorkTaskStatus.Cancelled, ct);
            var done = await _db.Tasks.AsNoTracking().CountAsync(t => t.SprintId == task.SprintId && t.Status == WorkTaskStatus.Done, ct);
            sprintProgress = new { sprintId = task.SprintId, totalTasks = total, doneTasks = done };
        }

        var detail = await GetTaskDetailAsync(userId, task.Id, ct);
        var reviewer = await GetUserChipAsync(userId, ct);

        await _realtime.SendToProjectAsync(task.ProjectId, "TaskApproved", new
        {
            taskId = task.Id,
            taskCode = task.TaskCode,
            reviewedBy = reviewer,
            completedAt = now,
            sprintProgress,
            rowVersion = detail.RowVersion
        }, ct);

        var notifyTarget = task.AssigneeId ?? review.SubmittedById;
        if (notifyTarget != userId)
        {
            await _notifications.NotifyAsync(
                notifyTarget,
                NotificationEventType.Approved,
                $"Đã phê duyệt: {task.TaskCode}",
                $"{reviewer.FullName} đã duyệt hoàn thành công việc {task.TaskCode} ({task.Title}).",
                $"/projects/{task.ProjectId}/tasks/{task.Id}",
                access.Project.WorkspaceId,
                task.ProjectId,
                task.Id,
                ct);
        }

        return detail;
    }

    public async Task<TaskDetailDto> RejectReviewAsync(Guid userId, Guid taskId, RejectReviewRequest req, CancellationToken ct = default)
    {
        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId, ct)
                   ?? throw new NotFoundException("Không tìm thấy công việc.");

        // BR-04: Only PM or WS Owner/Admin can reject
        var access = await _permissions.EnsureProjectRoleAsync(userId, task.ProjectId, ProjectRole.ProjectManager, requireWrite: true, ct);

        if (task.IsLocked)
            throw new ForbiddenException("Công việc đã bị khóa (BR-06).", ErrorCodes.TaskLocked);

        if (task.Status != WorkTaskStatus.InReview)
            throw new ValidationAppException("Chỉ có thể từ chối công việc đang ở trạng thái In Review (BR-04).", ErrorCodes.InvalidStatusTransition);

        // BR-04: Mandatory reject reason
        if (string.IsNullOrWhiteSpace(req.ReviewNote))
        {
            throw new ValidationAppException(
                "Bắt buộc nhập lý do từ chối (reviewNote) khi yêu cầu chỉnh sửa lại công việc (BR-04).",
                ErrorCodes.RejectReasonRequired);
        }

        ApplyRowVersionCheck(task, req.RowVersion);

        var inProgressCol = await _db.BoardColumns
            .Where(c => c.ProjectId == task.ProjectId)
            .OrderBy(c => c.ColumnCategory == ColumnCategory.InProgress ? 0 : 1)
            .ThenBy(c => c.SortOrder)
            .FirstAsync(ct);

        var maxOrder = await _db.Tasks.AsNoTracking()
            .Where(t => t.ProjectId == task.ProjectId && t.SprintId == task.SprintId && t.ColumnId == inProgressCol.Id)
            .Select(t => (decimal?)t.BoardOrder)
            .MaxAsync(ct) ?? 0m;

        var now = DateTime.UtcNow;
        var note = req.ReviewNote.Trim();

        task.ColumnId = inProgressCol.Id;
        task.Status = WorkTaskStatus.InProgress;
        task.BoardOrder = maxOrder + FractionalIndexHelper.Step;
        task.ReviewedById = userId;
        task.ReviewedAt = now;
        task.ReopenCount += 1;

        var review = await _db.TaskReviews
            .Where(r => r.TaskId == task.Id && r.Decision == ReviewDecision.Pending)
            .OrderByDescending(r => r.SubmittedAt)
            .FirstOrDefaultAsync(ct);

        if (review is null)
        {
            review = new TaskReview
            {
                TaskId = task.Id,
                SubmittedById = task.AssigneeId ?? task.ReporterId,
                SubmittedAt = task.SubmittedForReviewAt ?? now
            };
            _db.TaskReviews.Add(review);
        }

        review.ReviewerId = userId;
        review.Decision = ReviewDecision.Rejected;
        review.ReviewNote = note;
        review.ReviewedAt = now;

        // Auto system comment containing reject reason (UC-26 A1)
        var sysComment = new TaskComment
        {
            TaskId = task.Id,
            AuthorId = userId,
            Content = $"[Yêu cầu chỉnh sửa / Rejected] {note}",
            IsSystemComment = true,
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.TaskComments.Add(sysComment);

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = access.Project.WorkspaceId,
            ProjectId = task.ProjectId,
            TaskId = task.Id,
            ActorId = userId,
            ActionType = "TASK_REJECTED",
            OldValueJson = "{\"status\":\"InReview\"}",
            NewValueJson = JsonSerializer.Serialize(new { status = "InProgress", reviewNote = note, reopenCount = task.ReopenCount })
        });

        await SaveWithConcurrencySnapshotAsync(task.Id, userId, ct);

        var detail = await GetTaskDetailAsync(userId, task.Id, ct);
        var reviewer = await GetUserChipAsync(userId, ct);

        await _realtime.SendToProjectAsync(task.ProjectId, "TaskRejected", new
        {
            taskId = task.Id,
            taskCode = task.TaskCode,
            reviewedBy = reviewer,
            reviewNote = note,
            reopenCount = task.ReopenCount,
            rowVersion = detail.RowVersion
        }, ct);

        var notifyTarget = task.AssigneeId ?? review.SubmittedById;
        if (notifyTarget != userId)
        {
            await _notifications.NotifyAsync(
                notifyTarget,
                NotificationEventType.Rejected,
                $"Yêu cầu chỉnh sửa: {task.TaskCode}",
                $"{reviewer.FullName} đã trả {task.TaskCode} về In Progress. Lý do: {note}",
                $"/projects/{task.ProjectId}/tasks/{task.Id}",
                access.Project.WorkspaceId,
                task.ProjectId,
                task.Id,
                ct);
        }

        return detail;
    }

    public async Task<TaskDetailDto> ReopenTaskAsync(Guid userId, Guid taskId, ReopenTaskRequest? req, CancellationToken ct = default)
    {
        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId, ct)
                   ?? throw new NotFoundException("Không tìm thấy công việc.");

        var access = await _permissions.EnsureProjectRoleAsync(userId, task.ProjectId, ProjectRole.ProjectManager, requireWrite: true, ct);

        if (task.IsLocked)
            throw new ForbiddenException("Không thể mở lại công việc thuộc Sprint đã đóng (BR-06).", ErrorCodes.TaskLocked);

        if (task.Status != WorkTaskStatus.Done)
            throw new ValidationAppException("Chỉ có thể mở lại công việc đang ở trạng thái Done.", ErrorCodes.InvalidStatusTransition);

        ApplyRowVersionCheck(task, req?.RowVersion);

        var inProgressCol = await _db.BoardColumns
            .Where(c => c.ProjectId == task.ProjectId)
            .OrderBy(c => c.ColumnCategory == ColumnCategory.InProgress ? 0 : 1)
            .ThenBy(c => c.SortOrder)
            .FirstAsync(ct);

        task.ColumnId = inProgressCol.Id;
        task.Status = WorkTaskStatus.InProgress;
        task.CompletedAt = null;
        task.ReopenCount += 1;

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = access.Project.WorkspaceId,
            ProjectId = task.ProjectId,
            TaskId = task.Id,
            ActorId = userId,
            ActionType = "TASK_REOPENED",
            OldValueJson = "{\"status\":\"Done\"}",
            NewValueJson = JsonSerializer.Serialize(new { status = "InProgress", reason = req?.Reason, reopenCount = task.ReopenCount })
        });

        await SaveWithConcurrencySnapshotAsync(task.Id, userId, ct);

        if (task.SprintId.HasValue)
        {
            await _sprintService.UpsertTodaySnapshotAsync(task.SprintId.Value, ct);
        }

        var detail = await GetTaskDetailAsync(userId, task.Id, ct);
        var actor = await GetUserChipAsync(userId, ct);

        await _realtime.SendToProjectAsync(task.ProjectId, "TaskReopened", new
        {
            taskId = task.Id,
            reopenedBy = actor,
            rowVersion = detail.RowVersion
        }, ct);

        return detail;
    }

    public async Task<List<TaskReviewDto>> GetTaskReviewsAsync(Guid userId, Guid taskId, CancellationToken ct = default)
    {
        var task = await _db.Tasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == taskId, ct)
                   ?? throw new NotFoundException("Không tìm thấy công việc.");
        await _permissions.EnsureProjectRoleAsync(userId, task.ProjectId, ProjectRole.Viewer, requireWrite: false, ct);

        var reviews = await _db.TaskReviews.AsNoTracking()
            .Where(r => r.TaskId == taskId)
            .Include(r => r.SubmittedBy)
            .Include(r => r.Reviewer)
            .OrderByDescending(r => r.SubmittedAt)
            .ToListAsync(ct);

        return reviews.Select(MapReview).ToList();
    }

    // --- Subtasks ---

    public async Task<SubtaskDto> CreateSubtaskAsync(Guid userId, Guid taskId, CreateSubtaskRequest req, CancellationToken ct = default)
    {
        var task = await _db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId, ct)
                   ?? throw new NotFoundException("Không tìm thấy công việc.");
        var access = await _permissions.EnsureProjectRoleAsync(userId, task.ProjectId, ProjectRole.TeamMember, requireWrite: true, ct);

        if (task.IsLocked)
            throw new ForbiddenException("Công việc đã bị khóa (BR-06).", ErrorCodes.TaskLocked);

        if (req.AssigneeId.HasValue)
            await ValidateAssigneeAsync(access.Project, req.AssigneeId.Value, ct);

        var maxSort = await _db.Subtasks.Where(s => s.TaskId == taskId).Select(s => (int?)s.SortOrder).MaxAsync(ct) ?? 0;

        var subtask = new Subtask
        {
            TaskId = taskId,
            Title = req.Title.Trim(),
            AssigneeId = req.AssigneeId,
            SortOrder = maxSort + 1,
            CreatedAt = DateTime.UtcNow
        };
        _db.Subtasks.Add(subtask);
        await _db.SaveChangesAsync(ct);

        var assignee = req.AssigneeId.HasValue ? await GetUserChipAsync(req.AssigneeId.Value, ct) : null;
        return new SubtaskDto(subtask.Id, subtask.TaskId, subtask.Title, subtask.IsCompleted, assignee, subtask.SortOrder, subtask.CompletedAt, subtask.CreatedAt);
    }

    public async Task<SubtaskDto> UpdateSubtaskAsync(Guid userId, Guid taskId, Guid subtaskId, UpdateSubtaskRequest req, CancellationToken ct = default)
    {
        var subtask = await _db.Subtasks
            .Include(s => s.Task)
            .FirstOrDefaultAsync(s => s.Id == subtaskId && s.TaskId == taskId, ct)
            ?? throw new NotFoundException("Không tìm thấy Subtask.");

        var access = await _permissions.EnsureProjectRoleAsync(userId, subtask.Task.ProjectId, ProjectRole.TeamMember, requireWrite: true, ct);

        if (subtask.Task.IsLocked)
            throw new ForbiddenException("Công việc đã bị khóa (BR-06).", ErrorCodes.TaskLocked);

        if (!string.IsNullOrWhiteSpace(req.Title)) subtask.Title = req.Title.Trim();
        if (req.IsCompleted.HasValue)
        {
            subtask.IsCompleted = req.IsCompleted.Value;
            subtask.CompletedAt = req.IsCompleted.Value ? DateTime.UtcNow : null;
        }
        if (req.AssigneeId.HasValue)
        {
            await ValidateAssigneeAsync(access.Project, req.AssigneeId.Value, ct);
            subtask.AssigneeId = req.AssigneeId;
        }
        if (req.SortOrder.HasValue) subtask.SortOrder = req.SortOrder.Value;

        await _db.SaveChangesAsync(ct);
        var assignee = subtask.AssigneeId.HasValue ? await GetUserChipAsync(subtask.AssigneeId.Value, ct) : null;
        return new SubtaskDto(subtask.Id, subtask.TaskId, subtask.Title, subtask.IsCompleted, assignee, subtask.SortOrder, subtask.CompletedAt, subtask.CreatedAt);
    }

    public async Task DeleteSubtaskAsync(Guid userId, Guid taskId, Guid subtaskId, CancellationToken ct = default)
    {
        var subtask = await _db.Subtasks
            .Include(s => s.Task)
            .FirstOrDefaultAsync(s => s.Id == subtaskId && s.TaskId == taskId, ct)
            ?? throw new NotFoundException("Không tìm thấy Subtask.");

        await _permissions.EnsureProjectRoleAsync(userId, subtask.Task.ProjectId, ProjectRole.TeamMember, requireWrite: true, ct);

        if (subtask.Task.IsLocked)
            throw new ForbiddenException("Công việc đã bị khóa (BR-06).", ErrorCodes.TaskLocked);

        _db.Subtasks.Remove(subtask);
        await _db.SaveChangesAsync(ct);
    }

    // --- Dependencies ---

    public async Task<TaskDependencyDto> AddDependencyAsync(Guid userId, Guid taskId, CreateDependencyRequest req, CancellationToken ct = default)
    {
        var task = await _db.Tasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == taskId, ct)
                   ?? throw new NotFoundException("Không tìm thấy công việc.");
        await _permissions.EnsureProjectRoleAsync(userId, task.ProjectId, ProjectRole.TeamMember, requireWrite: true, ct);

        if (task.IsLocked)
            throw new ForbiddenException("Công việc đã bị khóa (BR-06).", ErrorCodes.TaskLocked);

        if (req.DependsOnTaskId == taskId)
            throw new ValidationAppException("Công việc không thể tự phụ thuộc vào chính nó.");

        var dependsOn = await _db.Tasks.AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == req.DependsOnTaskId && t.ProjectId == task.ProjectId, ct)
            ?? throw new NotFoundException("Không tìm thấy công việc phụ thuộc trong cùng dự án.");

        if (await _db.TaskDependencies.AnyAsync(d => d.TaskId == taskId && d.DependsOnTaskId == req.DependsOnTaskId, ct))
            throw new ConflictException("Quan hệ phụ thuộc này đã tồn tại.");

        var dep = new TaskDependency
        {
            TaskId = taskId,
            DependsOnTaskId = req.DependsOnTaskId,
            DependencyType = req.DependencyType,
            CreatedAt = DateTime.UtcNow
        };
        _db.TaskDependencies.Add(dep);
        await _db.SaveChangesAsync(ct);

        return new TaskDependencyDto(dep.Id, dep.TaskId, dep.DependsOnTaskId, dependsOn.TaskCode, dependsOn.Title, dependsOn.Status, dep.DependencyType);
    }

    public async Task DeleteDependencyAsync(Guid userId, Guid taskId, Guid dependencyId, CancellationToken ct = default)
    {
        var dep = await _db.TaskDependencies
            .Include(d => d.Task)
            .FirstOrDefaultAsync(d => d.Id == dependencyId && d.TaskId == taskId, ct)
            ?? throw new NotFoundException("Không tìm thấy liên kết phụ thuộc.");

        await _permissions.EnsureProjectRoleAsync(userId, dep.Task.ProjectId, ProjectRole.TeamMember, requireWrite: true, ct);
        _db.TaskDependencies.Remove(dep);
        await _db.SaveChangesAsync(ct);
    }

    // --- Helpers ---

    private async Task NotifySubmittedReviewAsync(
        Project project,
        WorkTask task,
        Guid reviewId,
        UserChipDto actor,
        DateTime submittedAt,
        string rowVersion,
        CancellationToken ct)
    {
        await _realtime.SendToProjectAsync(project.Id, "TaskSubmittedForReview", new
        {
            taskId = task.Id,
            taskCode = task.TaskCode,
            reviewId,
            submittedBy = actor,
            submittedAt,
            rowVersion
        }, ct);

        var pmIds = await _db.ProjectMembers.AsNoTracking()
            .Where(pm => pm.ProjectId == project.Id && pm.Role == ProjectRole.ProjectManager && pm.UserId != actor.Id)
            .Select(pm => pm.UserId)
            .ToListAsync(ct);

        var wsAdminIds = await _db.WorkspaceMembers.AsNoTracking()
            .Where(wm => wm.WorkspaceId == project.WorkspaceId && wm.IsActive
                         && (wm.Role == WorkspaceRole.Owner || wm.Role == WorkspaceRole.Admin)
                         && wm.UserId != actor.Id)
            .Select(wm => wm.UserId)
            .ToListAsync(ct);

        foreach (var pmId in pmIds.Concat(wsAdminIds).Distinct())
        {
            await _notifications.NotifyAsync(
                pmId,
                NotificationEventType.SubmittedReview,
                $"Chờ kiểm duyệt: {task.TaskCode}",
                $"{actor.FullName} đã đánh dấu hoàn thành {task.TaskCode} ({task.Title}) — chờ bạn duyệt sang Done.",
                $"/projects/{project.Id}/tasks/{task.Id}",
                project.WorkspaceId,
                project.Id,
                task.Id,
                ct);
        }
    }

    private async Task ValidateAssigneeAsync(Project project, Guid assigneeId, CancellationToken ct)
    {
        // BR-02: Assignee must be PM or TeamMember of the project (or WS Owner/Admin); NEVER Viewer
        var prjRole = await _db.ProjectMembers.AsNoTracking()
            .Where(pm => pm.ProjectId == project.Id && pm.UserId == assigneeId)
            .Select(pm => (ProjectRole?)pm.Role)
            .FirstOrDefaultAsync(ct);

        if (prjRole is ProjectRole.ProjectManager or ProjectRole.TeamMember) return;

        var wsRole = await _db.WorkspaceMembers.AsNoTracking()
            .Where(wm => wm.WorkspaceId == project.WorkspaceId && wm.UserId == assigneeId && wm.IsActive)
            .Select(wm => (WorkspaceRole?)wm.Role)
            .FirstOrDefaultAsync(ct);

        if (wsRole is WorkspaceRole.Owner or WorkspaceRole.Admin) return;

        throw new ValidationAppException(
            "Chỉ có thể phân công công việc cho Project Manager hoặc Team Member của dự án (không giao cho Viewer - BR-02).",
            ErrorCodes.InvalidAssignee);
    }

    private void ApplyRowVersionCheck(WorkTask task, string? base64RowVersion)
    {
        if (string.IsNullOrWhiteSpace(base64RowVersion)) return;

        var clientBytes = FractionalIndexHelper.FromBase64RowVersion(base64RowVersion);
        if (clientBytes is null)
        {
            throw new ValidationAppException("RowVersion không đúng định dạng Base64.");
        }

        _db.Entry(task).Property(t => t.RowVersion).OriginalValue = clientBytes;
    }

    private async Task SaveWithConcurrencySnapshotAsync(Guid taskId, Guid userId, CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            var latest = await GetTaskDetailAsync(userId, taskId, ct);
            throw new ConflictException(
                "Công việc vừa được thành viên khác cập nhật (xung đột RowVersion - BR-08). Vui lòng đồng bộ lại dữ liệu mới nhất.",
                ErrorCodes.ConcurrencyConflict,
                latest);
        }
    }

    private async Task<UserChipDto> GetUserChipAsync(Guid userId, CancellationToken ct)
    {
        var u = await _db.Users.AsNoTracking().FirstAsync(x => x.Id == userId, ct);
        return new UserChipDto(u.Id, u.FullName, u.Email, u.AvatarUrl);
    }

    public static async Task<List<TaskSummaryDto>> QueryTaskSummariesAsync(AlignoDbContext db, IQueryable<WorkTask> query, CancellationToken ct)
    {
        var tasks = await query
            .Include(t => t.Project)
            .Include(t => t.Sprint)
            .Include(t => t.Assignee)
            .Include(t => t.TaskLabels).ThenInclude(tl => tl.Label)
            .ToListAsync(ct);

        if (tasks.Count == 0) return [];
        var taskIds = tasks.Select(t => t.Id).ToList();

        var subtaskStats = await db.Subtasks.AsNoTracking()
            .Where(s => taskIds.Contains(s.TaskId))
            .GroupBy(s => s.TaskId)
            .Select(g => new { g.Key, Total = g.Count(), Done = g.Count(s => s.IsCompleted) })
            .ToDictionaryAsync(x => x.Key, ct);

        var commentCounts = await db.TaskComments.AsNoTracking()
            .Where(c => taskIds.Contains(c.TaskId))
            .GroupBy(c => c.TaskId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        var attachmentCounts = await db.TaskAttachments.AsNoTracking()
            .Where(a => taskIds.Contains(a.TaskId))
            .GroupBy(a => a.TaskId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        return tasks.Select(t =>
        {
            var st = subtaskStats.GetValueOrDefault(t.Id);
            return new TaskSummaryDto(
                t.Id,
                t.ProjectId,
                t.Project.ProjectKey,
                t.SprintId,
                t.Sprint?.Name,
                t.ColumnId,
                t.TaskCode,
                t.Title,
                t.TaskType,
                t.Priority,
                t.Status,
                t.StoryPoints,
                t.EstimateHours,
                t.TotalLoggedMinutes,
                t.BacklogRank,
                t.BoardOrder,
                t.Assignee is null ? null : new UserChipDto(t.Assignee.Id, t.Assignee.FullName, t.Assignee.Email, t.Assignee.AvatarUrl),
                t.StartDate,
                t.DueDate,
                t.ReopenCount,
                t.IsLocked,
                st?.Total ?? 0,
                st?.Done ?? 0,
                commentCounts.GetValueOrDefault(t.Id),
                attachmentCounts.GetValueOrDefault(t.Id),
                t.TaskLabels.Select(tl => new LabelDto(tl.Label.Id, tl.Label.ProjectId, tl.Label.Name, tl.Label.ColorHex)).ToList(),
                FractionalIndexHelper.ToBase64RowVersion(t.RowVersion),
                t.CreatedAt,
                t.UpdatedAt);
        }).ToList();
    }

    private static TaskDetailDto MapTaskDetail(WorkTask t, ProjectRole currentUserRole = ProjectRole.Viewer) => new(
        t.Id,
        t.ProjectId,
        t.Project.ProjectKey,
        t.SprintId,
        t.Sprint?.Name,
        t.ColumnId,
        t.Column?.Name,
        t.TaskCode,
        t.Title,
        t.Description,
        t.TaskType,
        t.Priority,
        t.Status,
        t.StoryPoints,
        t.EstimateHours,
        t.TotalLoggedMinutes,
        t.BacklogRank,
        t.BoardOrder,
        t.Assignee is null ? null : new UserChipDto(t.Assignee.Id, t.Assignee.FullName, t.Assignee.Email, t.Assignee.AvatarUrl),
        new UserChipDto(t.Reporter.Id, t.Reporter.FullName, t.Reporter.Email, t.Reporter.AvatarUrl),
        t.ReviewedBy is null ? null : new UserChipDto(t.ReviewedBy.Id, t.ReviewedBy.FullName, t.ReviewedBy.Email, t.ReviewedBy.AvatarUrl),
        t.StartDate,
        t.DueDate,
        t.SubmittedForReviewAt,
        t.ReviewedAt,
        t.CompletedAt,
        t.ReopenCount,
        t.IsLocked,
        FractionalIndexHelper.ToBase64RowVersion(t.RowVersion),
        t.TaskLabels.Select(tl => new LabelDto(tl.Label.Id, tl.Label.ProjectId, tl.Label.Name, tl.Label.ColorHex)).ToList(),
        t.Subtasks.OrderBy(s => s.SortOrder).Select(s => new SubtaskDto(
            s.Id, s.TaskId, s.Title, s.IsCompleted,
            s.Assignee is null ? null : new UserChipDto(s.Assignee.Id, s.Assignee.FullName, s.Assignee.Email, s.Assignee.AvatarUrl),
            s.SortOrder, s.CompletedAt, s.CreatedAt)).ToList(),
        t.Reviews.OrderByDescending(r => r.SubmittedAt).Select(MapReview).ToList(),
        t.Dependencies.Select(d => new TaskDependencyDto(
            d.Id, d.TaskId, d.DependsOnTaskId, d.DependsOnTask.TaskCode, d.DependsOnTask.Title, d.DependsOnTask.Status, d.DependencyType)).ToList(),
        t.CreatedAt,
        t.UpdatedAt,
        currentUserRole);

    private static TaskReviewDto MapReview(TaskReview r) => new(
        r.Id,
        r.TaskId,
        new UserChipDto(r.SubmittedBy.Id, r.SubmittedBy.FullName, r.SubmittedBy.Email, r.SubmittedBy.AvatarUrl),
        r.SubmittedAt,
        r.Reviewer is null ? null : new UserChipDto(r.Reviewer.Id, r.Reviewer.FullName, r.Reviewer.Email, r.Reviewer.AvatarUrl),
        r.Decision,
        r.ReviewNote,
        r.ReviewedAt);
}
