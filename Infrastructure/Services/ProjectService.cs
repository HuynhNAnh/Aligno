using Aligno.Application.Common;
using Aligno.Application.DTOs.Projects;
using Aligno.Application.Interfaces;
using Aligno.Domain.Entities;
using Aligno.Domain.Enums;
using Aligno.Domain.Exceptions;
using Aligno.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.Services;

public class ProjectService
{
    private readonly AlignoDbContext _db;
    private readonly IPermissionService _permissions;
    private readonly IRealtimeNotifier _realtime;
    private readonly INotificationDispatcher _notifications;

    public ProjectService(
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

    public async Task<List<ProjectDto>> GetWorkspaceProjectsAsync(Guid userId, Guid workspaceId, CancellationToken ct = default)
    {
        var wsAccess = await _permissions.EnsureWorkspaceRoleAsync(userId, workspaceId, WorkspaceRole.Member, ct);
        var isWsAdminOrOwner = wsAccess.Role is WorkspaceRole.Owner or WorkspaceRole.Admin;

        var projectsQuery = _db.Projects.AsNoTracking()
            .Where(p => p.WorkspaceId == workspaceId);

        if (!isWsAdminOrOwner)
        {
            projectsQuery = projectsQuery.Where(p =>
                p.Visibility == ProjectVisibility.Workspace ||
                p.Members.Any(m => m.UserId == userId));
        }

        var projects = await projectsQuery.OrderByDescending(p => p.CreatedAt).ToListAsync(ct);
        var projectIds = projects.Select(p => p.Id).ToList();

        var myProjectRoles = await _db.ProjectMembers.AsNoTracking()
            .Where(pm => projectIds.Contains(pm.ProjectId) && pm.UserId == userId)
            .ToDictionaryAsync(pm => pm.ProjectId, pm => pm.Role, ct);

        var memberCounts = await _db.ProjectMembers.AsNoTracking()
            .Where(pm => projectIds.Contains(pm.ProjectId))
            .GroupBy(pm => pm.ProjectId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        var taskCounts = await _db.Tasks.AsNoTracking()
            .Where(t => projectIds.Contains(t.ProjectId))
            .GroupBy(t => t.ProjectId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        var activeSprints = await _db.Sprints.AsNoTracking()
            .Where(s => projectIds.Contains(s.ProjectId) && s.Status == SprintStatus.Active)
            .ToDictionaryAsync(s => s.ProjectId, ct);

        var activeSprintIds = activeSprints.Values.Select(s => s.Id).ToList();
        var sprintTaskStats = await _db.Tasks.AsNoTracking()
            .Where(t => t.SprintId != null && activeSprintIds.Contains(t.SprintId.Value) && t.Status != WorkTaskStatus.Cancelled)
            .GroupBy(t => t.SprintId!.Value)
            .Select(g => new
            {
                SprintId = g.Key,
                Total = g.Count(),
                Done = g.Count(t => t.Status == WorkTaskStatus.Done)
            })
            .ToDictionaryAsync(x => x.SprintId, ct);

        return projects.Select(p =>
        {
            var effectiveRole = isWsAdminOrOwner
                ? ProjectRole.ProjectManager
                : myProjectRoles.GetValueOrDefault(p.Id, ProjectRole.Viewer);

            ActiveSprintSummaryDto? sprintSummary = null;
            if (activeSprints.TryGetValue(p.Id, out var sp))
            {
                var st = sprintTaskStats.GetValueOrDefault(sp.Id);
                sprintSummary = new ActiveSprintSummaryDto(
                    sp.Id, sp.Name, sp.StartDate, sp.EndDate,
                    sp.CommittedPoints, sp.CompletedPoints,
                    st?.Total ?? 0, st?.Done ?? 0);
            }

            return new ProjectDto(
                p.Id, p.WorkspaceId, p.Name, p.ProjectKey, p.Description,
                p.Visibility, p.Status, p.DefaultSprintDays,
                p.StartDate, p.EndDate, effectiveRole,
                memberCounts.GetValueOrDefault(p.Id),
                taskCounts.GetValueOrDefault(p.Id),
                sprintSummary, p.CreatedAt);
        }).ToList();
    }

    public async Task<ProjectDto> CreateProjectAsync(Guid userId, Guid workspaceId, CreateProjectRequest req, CancellationToken ct = default)
    {
        await _permissions.EnsureWorkspaceRoleAsync(userId, workspaceId, WorkspaceRole.Admin, ct);

        var key = req.ProjectKey.Trim().ToUpperInvariant();
        if (await _db.Projects.AnyAsync(p => p.WorkspaceId == workspaceId && p.ProjectKey == key, ct))
        {
            throw new ConflictException($"Mã dự án '{key}' đã tồn tại trong Workspace này.");
        }

        var now = DateTime.UtcNow;
        var project = new Project
        {
            WorkspaceId = workspaceId,
            Name = req.Name.Trim(),
            ProjectKey = key,
            Description = req.Description?.Trim(),
            Visibility = req.Visibility,
            Status = ProjectStatus.Active,
            DefaultSprintDays = req.DefaultSprintDays,
            StartDate = req.StartDate,
            EndDate = req.EndDate,
            CreatedById = userId,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.Projects.Add(project);

        _db.ProjectMembers.Add(new ProjectMember
        {
            Project = project,
            UserId = userId,
            Role = ProjectRole.ProjectManager,
            JoinedAt = now
        });

        // For Workspace-visible projects, auto-enroll all existing active workspace members so they appear in Project Members & Assignee lists
        if (req.Visibility == ProjectVisibility.Workspace)
        {
            var wsMembers = await _db.WorkspaceMembers.AsNoTracking()
                .Where(wm => wm.WorkspaceId == workspaceId && wm.IsActive && wm.UserId != userId)
                .ToListAsync(ct);

            foreach (var wm in wsMembers)
            {
                _db.ProjectMembers.Add(new ProjectMember
                {
                    Project = project,
                    UserId = wm.UserId,
                    Role = wm.Role is WorkspaceRole.Owner or WorkspaceRole.Admin
                        ? ProjectRole.ProjectManager
                        : ProjectRole.TeamMember,
                    JoinedAt = now
                });
            }
        }

        // 4 Standard Kanban Columns (BR-09: In Review & Done are protected system columns)
        _db.BoardColumns.AddRange(
            new BoardColumn { Project = project, Name = "To Do", ColumnCategory = ColumnCategory.ToDo, IsSystemColumn = false, ColorHex = "#64748B", SortOrder = 1, CreatedAt = now },
            new BoardColumn { Project = project, Name = "In Progress", ColumnCategory = ColumnCategory.InProgress, IsSystemColumn = false, ColorHex = "#3B82F6", SortOrder = 2, CreatedAt = now },
            new BoardColumn { Project = project, Name = "In Review", ColumnCategory = ColumnCategory.InReview, IsSystemColumn = true, ColorHex = "#F59E0B", SortOrder = 3, CreatedAt = now },
            new BoardColumn { Project = project, Name = "Done", ColumnCategory = ColumnCategory.Done, IsSystemColumn = true, ColorHex = "#10B981", SortOrder = 4, CreatedAt = now }
        );

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = workspaceId,
            Project = project,
            ActorId = userId,
            ActionType = "PROJECT_CREATED",
            NewValueJson = $"{{\"name\":\"{project.Name}\",\"key\":\"{project.ProjectKey}\"}}"
        });

        await _db.SaveChangesAsync(ct);
        return await GetProjectDetailAsync(userId, project.Id, ct);
    }

    public async Task<ProjectDto> GetProjectDetailAsync(Guid userId, Guid projectId, CancellationToken ct = default)
    {
        var access = await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.Viewer, requireWrite: false, ct);
        var p = access.Project;

        var memberCount = await _db.ProjectMembers.AsNoTracking().CountAsync(pm => pm.ProjectId == projectId, ct);
        var taskCount = await _db.Tasks.AsNoTracking().CountAsync(t => t.ProjectId == projectId, ct);

        ActiveSprintSummaryDto? sprintSummary = null;
        var activeSprint = await _db.Sprints.AsNoTracking()
            .FirstOrDefaultAsync(s => s.ProjectId == projectId && s.Status == SprintStatus.Active, ct);

        if (activeSprint is not null)
        {
            var total = await _db.Tasks.AsNoTracking().CountAsync(t => t.SprintId == activeSprint.Id && t.Status != WorkTaskStatus.Cancelled, ct);
            var done = await _db.Tasks.AsNoTracking().CountAsync(t => t.SprintId == activeSprint.Id && t.Status == WorkTaskStatus.Done, ct);
            sprintSummary = new ActiveSprintSummaryDto(
                activeSprint.Id, activeSprint.Name, activeSprint.StartDate, activeSprint.EndDate,
                activeSprint.CommittedPoints, activeSprint.CompletedPoints, total, done);
        }

        return new ProjectDto(
            p.Id, p.WorkspaceId, p.Name, p.ProjectKey, p.Description,
            p.Visibility, p.Status, p.DefaultSprintDays,
            p.StartDate, p.EndDate, access.EffectiveProjectRole,
            memberCount, taskCount, sprintSummary, p.CreatedAt);
    }

    public async Task<ProjectDto> UpdateProjectAsync(Guid userId, Guid projectId, UpdateProjectRequest req, CancellationToken ct = default)
    {
        var access = await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.ProjectManager, requireWrite: true, ct);
        if (req.StartDate.HasValue && req.EndDate.HasValue && req.EndDate < req.StartDate)
        {
            throw new ValidationAppException("Ngày kết thúc dự án phải >= ngày bắt đầu.");
        }

        access.Project.Name = req.Name.Trim();
        access.Project.Description = req.Description?.Trim();
        access.Project.Visibility = req.Visibility;
        if (req.Status != ProjectStatus.Archived)
        {
            access.Project.Status = req.Status;
        }
        access.Project.DefaultSprintDays = Math.Clamp(req.DefaultSprintDays, 1, 90);
        access.Project.StartDate = req.StartDate;
        access.Project.EndDate = req.EndDate;

        // If project is Workspace-visible, ensure all active workspace members are recorded in ProjectMembers
        if (req.Visibility == ProjectVisibility.Workspace)
        {
            var existingMemberIds = await _db.ProjectMembers.AsNoTracking()
                .Where(pm => pm.ProjectId == projectId)
                .Select(pm => pm.UserId)
                .ToListAsync(ct);
            var existingSet = existingMemberIds.ToHashSet();

            var missingWsMembers = await _db.WorkspaceMembers.AsNoTracking()
                .Where(wm => wm.WorkspaceId == access.Project.WorkspaceId && wm.IsActive)
                .ToListAsync(ct);

            var now = DateTime.UtcNow;
            foreach (var wm in missingWsMembers)
            {
                if (existingSet.Contains(wm.UserId)) continue;
                _db.ProjectMembers.Add(new ProjectMember
                {
                    ProjectId = projectId,
                    UserId = wm.UserId,
                    Role = wm.Role is WorkspaceRole.Owner or WorkspaceRole.Admin
                        ? ProjectRole.ProjectManager
                        : ProjectRole.TeamMember,
                    JoinedAt = now
                });
            }
        }

        await _db.SaveChangesAsync(ct);
        return await GetProjectDetailAsync(userId, projectId, ct);
    }

    public async Task<string?> UpdateBoardBackgroundAsync(Guid userId, Guid projectId, string? imageUrl, CancellationToken ct = default)
    {
        var access = await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.ProjectManager, requireWrite: true, ct);
        var url = string.IsNullOrWhiteSpace(imageUrl) ? null : imageUrl.Trim();
        if (url is not null &&
            (url.Length > 2048 || url.Any(char.IsControl) ||
             !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
             uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(uri.Host) ||
             !string.IsNullOrEmpty(uri.UserInfo)))
        {
            throw new ValidationAppException("Vui lòng nhập URL hình ảnh HTTPS hợp lệ (tối đa 2048 ký tự).");
        }

        access.Project.BoardBackgroundImageUrl = url;
        await _db.SaveChangesAsync(ct);
        await _realtime.SendToProjectAsync(projectId, "BoardBackgroundUpdated", new { projectId }, ct);
        return url;
    }

    public async Task<ProjectDto> ArchiveProjectAsync(Guid userId, Guid projectId, CancellationToken ct = default)
    {
        var access = await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.ProjectManager, requireWrite: false, ct);
        access.Project.Status = ProjectStatus.Archived;

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = access.Project.WorkspaceId,
            ProjectId = projectId,
            ActorId = userId,
            ActionType = "PROJECT_ARCHIVED"
        });

        await _db.SaveChangesAsync(ct);
        return await GetProjectDetailAsync(userId, projectId, ct);
    }

    public async Task<ProjectDto> RestoreProjectAsync(Guid userId, Guid projectId, CancellationToken ct = default)
    {
        var access = await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.ProjectManager, requireWrite: false, ct);
        access.Project.Status = ProjectStatus.Active;

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = access.Project.WorkspaceId,
            ProjectId = projectId,
            ActorId = userId,
            ActionType = "PROJECT_RESTORED"
        });

        await _db.SaveChangesAsync(ct);
        return await GetProjectDetailAsync(userId, projectId, ct);
    }

    public async Task DeleteProjectAsync(Guid userId, Guid projectId, CancellationToken ct = default)
    {
        var project = await _db.Projects.FirstOrDefaultAsync(p => p.Id == projectId, ct)
                      ?? throw new NotFoundException("Không tìm thấy dự án.");

        await _permissions.EnsureWorkspaceRoleAsync(userId, project.WorkspaceId, WorkspaceRole.Admin, ct);

        project.IsDeleted = true;
        project.DeletedAt = DateTime.UtcNow;

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = project.WorkspaceId,
            ProjectId = projectId,
            ActorId = userId,
            ActionType = "PROJECT_DELETED"
        });

        await _db.SaveChangesAsync(ct);
    }

    // --- Project Members ---

    public async Task<List<ProjectMemberDto>> GetMembersAsync(Guid userId, Guid projectId, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.Viewer, requireWrite: false, ct);

        return await _db.ProjectMembers.AsNoTracking()
            .Where(pm => pm.ProjectId == projectId)
            .Include(pm => pm.User)
            .OrderBy(pm => pm.Role)
            .ThenBy(pm => pm.User.FullName)
            .Select(pm => new ProjectMemberDto(
                pm.UserId, pm.User.Email, pm.User.FullName, pm.User.AvatarUrl, pm.User.JobTitle, pm.Role, pm.JoinedAt))
            .ToListAsync(ct);
    }

    public async Task<ProjectMemberDto> AddMemberAsync(Guid actorId, Guid projectId, AddProjectMemberRequest req, CancellationToken ct = default)
    {
        var access = await _permissions.EnsureProjectRoleAsync(actorId, projectId, ProjectRole.ProjectManager, requireWrite: true, ct);

        // BR-02: Only workspace members can be added to a project
        var inWorkspace = await _db.WorkspaceMembers.AsNoTracking()
            .AnyAsync(wm => wm.WorkspaceId == access.Project.WorkspaceId && wm.UserId == req.UserId && wm.IsActive, ct);

        if (!inWorkspace)
        {
            throw new ValidationAppException("Người dùng chưa thuộc Workspace nên không thể thêm vào dự án.");
        }

        if (await _db.ProjectMembers.AnyAsync(pm => pm.ProjectId == projectId && pm.UserId == req.UserId, ct))
        {
            throw new ConflictException("Thành viên này đã có mặt trong dự án.");
        }

        var member = new ProjectMember
        {
            ProjectId = projectId,
            UserId = req.UserId,
            Role = req.Role,
            JoinedAt = DateTime.UtcNow
        };
        _db.ProjectMembers.Add(member);
        await _db.SaveChangesAsync(ct);

        var user = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == req.UserId, ct);
        return new ProjectMemberDto(user.Id, user.Email, user.FullName, user.AvatarUrl, user.JobTitle, member.Role, member.JoinedAt);
    }

    public async Task<ProjectMemberDto> UpdateMemberRoleAsync(Guid actorId, Guid projectId, Guid targetUserId, UpdateProjectMemberRoleRequest req, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(actorId, projectId, ProjectRole.ProjectManager, requireWrite: true, ct);

        var member = await _db.ProjectMembers
            .Include(pm => pm.User)
            .FirstOrDefaultAsync(pm => pm.ProjectId == projectId && pm.UserId == targetUserId, ct)
            ?? throw new NotFoundException("Không tìm thấy thành viên trong dự án.");

        member.Role = req.Role;
        await _db.SaveChangesAsync(ct);

        return new ProjectMemberDto(member.UserId, member.User.Email, member.User.FullName, member.User.AvatarUrl, member.User.JobTitle, member.Role, member.JoinedAt);
    }

    public async Task RemoveMemberAsync(Guid actorId, Guid projectId, Guid targetUserId, CancellationToken ct = default)
    {
        var access = await _permissions.EnsureProjectRoleAsync(actorId, projectId, ProjectRole.ProjectManager, requireWrite: true, ct);

        var member = await _db.ProjectMembers
            .Include(pm => pm.User)
            .FirstOrDefaultAsync(pm => pm.ProjectId == projectId && pm.UserId == targetUserId, ct)
            ?? throw new NotFoundException("Không tìm thấy thành viên trong dự án.");

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        // BR-10: Unassign unfinished tasks, preserve TimeLogs & ActivityLogs
        var unfinishedTasks = await _db.Tasks
            .Where(t => t.ProjectId == projectId
                        && t.AssigneeId == targetUserId
                        && t.Status != WorkTaskStatus.Done
                        && t.Status != WorkTaskStatus.Cancelled)
            .ToListAsync(ct);

        foreach (var task in unfinishedTasks)
        {
            task.AssigneeId = null;
        }

        _db.ProjectMembers.Remove(member);

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = access.Project.WorkspaceId,
            ProjectId = projectId,
            ActorId = actorId,
            ActionType = "PROJECT_MEMBER_REMOVED",
            NewValueJson = $"{{\"removedUserId\":\"{targetUserId}\",\"unassignedTaskCount\":{unfinishedTasks.Count}}}"
        });

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        if (unfinishedTasks.Count > 0)
        {
            var pms = await _db.ProjectMembers.AsNoTracking()
                .Where(pm => pm.ProjectId == projectId && pm.Role == ProjectRole.ProjectManager)
                .Select(pm => pm.UserId)
                .ToListAsync(ct);

            foreach (var pmId in pms)
            {
                await _notifications.NotifyAsync(
                    pmId,
                    NotificationEventType.TaskAssigned,
                    $"Gỡ thành viên khỏi {access.Project.ProjectKey}",
                    $"{member.User.FullName} đã bị gỡ khỏi dự án. {unfinishedTasks.Count} công việc chưa Done đã chuyển sang Unassigned.",
                    $"/projects/{projectId}/board",
                    access.Project.WorkspaceId,
                    projectId,
                    null,
                    ct);
            }
        }
    }

    // --- Board Columns (UC-21, BR-09) ---

    public async Task<List<BoardColumnDto>> GetColumnsAsync(Guid userId, Guid projectId, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.Viewer, requireWrite: false, ct);

        return await _db.BoardColumns.AsNoTracking()
            .Where(c => c.ProjectId == projectId)
            .OrderBy(c => c.SortOrder)
            .Select(c => new BoardColumnDto(c.Id, c.ProjectId, c.Name, c.ColumnCategory, c.IsSystemColumn, c.WipLimit, c.ColorHex, c.SortOrder))
            .ToListAsync(ct);
    }

    public async Task<BoardColumnDto> CreateColumnAsync(Guid userId, Guid projectId, CreateBoardColumnRequest req, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.ProjectManager, requireWrite: true, ct);

        if (req.WipLimit.HasValue && req.WipLimit <= 0)
            throw new ValidationAppException("WIP limit phải lớn hơn 0.");

        var maxSort = await _db.BoardColumns.Where(c => c.ProjectId == projectId).Select(c => (int?)c.SortOrder).MaxAsync(ct) ?? 0;

        var col = new BoardColumn
        {
            ProjectId = projectId,
            Name = req.Name.Trim(),
            ColumnCategory = req.ColumnCategory,
            IsSystemColumn = false,
            WipLimit = req.WipLimit,
            ColorHex = req.ColorHex?.Trim(),
            SortOrder = req.SortOrder ?? (maxSort + 1),
            CreatedAt = DateTime.UtcNow
        };
        _db.BoardColumns.Add(col);
        await _db.SaveChangesAsync(ct);

        var columns = await GetColumnsAsync(userId, projectId, ct);
        await _realtime.SendToProjectAsync(projectId, "ColumnUpdated", new { action = "Created", columns }, ct);

        return new BoardColumnDto(col.Id, col.ProjectId, col.Name, col.ColumnCategory, col.IsSystemColumn, col.WipLimit, col.ColorHex, col.SortOrder);
    }

    public async Task<BoardColumnDto> UpdateColumnAsync(Guid userId, Guid projectId, Guid columnId, UpdateBoardColumnRequest req, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.ProjectManager, requireWrite: true, ct);

        if (req.WipLimit.HasValue && req.WipLimit <= 0)
            throw new ValidationAppException("WIP limit phải lớn hơn 0.");

        var col = await _db.BoardColumns.FirstOrDefaultAsync(c => c.Id == columnId && c.ProjectId == projectId, ct)
                  ?? throw new NotFoundException("Không tìm thấy cột Kanban.");

        col.Name = req.Name.Trim();
        col.WipLimit = req.WipLimit;
        col.ColorHex = req.ColorHex?.Trim();
        await _db.SaveChangesAsync(ct);

        var columns = await GetColumnsAsync(userId, projectId, ct);
        await _realtime.SendToProjectAsync(projectId, "ColumnUpdated", new { action = "Updated", columns }, ct);

        return new BoardColumnDto(col.Id, col.ProjectId, col.Name, col.ColumnCategory, col.IsSystemColumn, col.WipLimit, col.ColorHex, col.SortOrder);
    }

    public async Task<List<BoardColumnDto>> ReorderColumnsAsync(Guid userId, Guid projectId, ReorderColumnsRequest req, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.ProjectManager, requireWrite: true, ct);

        var cols = await _db.BoardColumns.Where(c => c.ProjectId == projectId).ToListAsync(ct);
        var orderMap = req.OrderedColumnIds.Select((id, idx) => (id, idx: idx + 1)).ToDictionary(x => x.id, x => x.idx);

        foreach (var col in cols)
        {
            if (orderMap.TryGetValue(col.Id, out var newOrder))
            {
                col.SortOrder = newOrder;
            }
        }

        await _db.SaveChangesAsync(ct);
        var updated = await GetColumnsAsync(userId, projectId, ct);
        await _realtime.SendToProjectAsync(projectId, "ColumnUpdated", new { action = "Reordered", columns = updated }, ct);
        return updated;
    }

    public async Task DeleteColumnAsync(Guid userId, Guid projectId, Guid columnId, Guid? targetColumnId, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.ProjectManager, requireWrite: true, ct);

        var col = await _db.BoardColumns.FirstOrDefaultAsync(c => c.Id == columnId && c.ProjectId == projectId, ct)
                  ?? throw new NotFoundException("Không tìm thấy cột Kanban.");

        // BR-09: System columns (In Review, Done) cannot be deleted
        if (col.IsSystemColumn)
        {
            throw new ValidationAppException(
                $"Không thể xóa cột hệ thống '{col.Name}' (In Review / Done được bảo vệ).",
                ErrorCodes.SystemColumnProtected);
        }

        var tasksInCol = await _db.Tasks.Where(t => t.ColumnId == columnId).ToListAsync(ct);
        if (tasksInCol.Count > 0)
        {
            if (!targetColumnId.HasValue || targetColumnId.Value == columnId)
            {
                throw new ValidationAppException(
                    "Cột đang chứa công việc. Vui lòng chỉ định cột đích (targetColumnId) để chuyển công việc trước khi xóa.",
                    ErrorCodes.TargetColumnRequired);
            }

            var targetCol = await _db.BoardColumns.FirstOrDefaultAsync(c => c.Id == targetColumnId.Value && c.ProjectId == projectId, ct)
                            ?? throw new NotFoundException("Cột đích không tồn tại trong dự án.");

            var mappedStatus = MapCategoryToStatus(targetCol.ColumnCategory);
            foreach (var task in tasksInCol)
            {
                task.ColumnId = targetCol.Id;
                task.Status = mappedStatus;
            }
        }

        _db.BoardColumns.Remove(col);
        await _db.SaveChangesAsync(ct);

        var columns = await GetColumnsAsync(userId, projectId, ct);
        await _realtime.SendToProjectAsync(projectId, "ColumnUpdated", new { action = "Deleted", columns }, ct);
    }

    // --- Labels ---

    public async Task<List<LabelDto>> GetLabelsAsync(Guid userId, Guid projectId, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.Viewer, requireWrite: false, ct);
        return await _db.Labels.AsNoTracking()
            .Where(l => l.ProjectId == projectId)
            .OrderBy(l => l.Name)
            .Select(l => new LabelDto(l.Id, l.ProjectId, l.Name, l.ColorHex))
            .ToListAsync(ct);
    }

    public async Task<LabelDto> CreateLabelAsync(Guid userId, Guid projectId, CreateLabelRequest req, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.ProjectManager, requireWrite: true, ct);
        var label = new Label { ProjectId = projectId, Name = req.Name.Trim(), ColorHex = req.ColorHex.Trim() };
        _db.Labels.Add(label);
        await _db.SaveChangesAsync(ct);
        return new LabelDto(label.Id, label.ProjectId, label.Name, label.ColorHex);
    }

    public async Task<LabelDto> UpdateLabelAsync(Guid userId, Guid projectId, Guid labelId, UpdateLabelRequest req, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.ProjectManager, requireWrite: true, ct);
        var label = await _db.Labels.FirstOrDefaultAsync(l => l.Id == labelId && l.ProjectId == projectId, ct)
                    ?? throw new NotFoundException("Không tìm thấy nhãn.");
        label.Name = req.Name.Trim();
        label.ColorHex = req.ColorHex.Trim();
        await _db.SaveChangesAsync(ct);
        return new LabelDto(label.Id, label.ProjectId, label.Name, label.ColorHex);
    }

    public async Task DeleteLabelAsync(Guid userId, Guid projectId, Guid labelId, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.ProjectManager, requireWrite: true, ct);
        var label = await _db.Labels.FirstOrDefaultAsync(l => l.Id == labelId && l.ProjectId == projectId, ct)
                    ?? throw new NotFoundException("Không tìm thấy nhãn.");

        await _db.TaskLabels.Where(tl => tl.LabelId == labelId).ExecuteDeleteAsync(ct);
        _db.Labels.Remove(label);
        await _db.SaveChangesAsync(ct);
    }

    public static WorkTaskStatus MapCategoryToStatus(ColumnCategory cat) => cat switch
    {
        ColumnCategory.ToDo => WorkTaskStatus.ToDo,
        ColumnCategory.InProgress => WorkTaskStatus.InProgress,
        ColumnCategory.Blocked => WorkTaskStatus.Blocked,
        ColumnCategory.InReview => WorkTaskStatus.InReview,
        ColumnCategory.Done => WorkTaskStatus.Done,
        ColumnCategory.Cancelled => WorkTaskStatus.Cancelled,
        _ => WorkTaskStatus.ToDo
    };
}
