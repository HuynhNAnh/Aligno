using Aligno.Application.Common;
using Aligno.Application.DTOs.Reports;
using Aligno.Application.DTOs.Tasks;
using Aligno.Application.Interfaces;
using Aligno.Domain.Enums;
using Aligno.Domain.Exceptions;
using Aligno.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.Services;

public class ReportService
{
    private readonly AlignoDbContext _db;
    private readonly IPermissionService _permissions;
    private readonly IReportExportService _exportService;

    public ReportService(AlignoDbContext db, IPermissionService permissions, IReportExportService exportService)
    {
        _db = db;
        _permissions = permissions;
        _exportService = exportService;
    }

    public async Task<PagedResult<MyTaskItemDto>> GetMyTasksAsync(
        Guid userId,
        Guid? workspaceId = null,
        WorkTaskStatus? status = null,
        TaskPriority? priority = null,
        bool? overdueOnly = null,
        string? search = null,
        int page = 1,
        int pageSize = 50,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var now = DateTime.UtcNow;

        var query = _db.Tasks.AsNoTracking()
            .Where(t => t.AssigneeId == userId && !t.Project.IsDeleted && !t.Project.Workspace.IsDeleted);

        if (workspaceId.HasValue) query = query.Where(t => t.Project.WorkspaceId == workspaceId.Value);
        if (status.HasValue) query = query.Where(t => t.Status == status.Value);
        if (priority.HasValue) query = query.Where(t => t.Priority == priority.Value);
        if (overdueOnly == true)
            query = query.Where(t => t.DueDate != null && t.DueDate < now && t.Status != WorkTaskStatus.Done && t.Status != WorkTaskStatus.Cancelled);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(t => EF.Functions.ILike(t.Title, pattern) || EF.Functions.ILike(t.TaskCode, pattern));
        }

        var total = await query.CountAsync(ct);

        var rawItems = await query
            .OrderBy(t => t.DueDate == null)
            .ThenBy(t => t.DueDate)
            .ThenByDescending(t => t.Priority)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(t => new
            {
                t.Id,
                WorkspaceId = t.Project.WorkspaceId,
                WorkspaceName = t.Project.Workspace.Name,
                t.ProjectId,
                ProjectName = t.Project.Name,
                t.Project.ProjectKey,
                t.TaskCode,
                t.Title,
                t.TaskType,
                t.Priority,
                t.Status,
                t.DueDate,
                IsOverdue = t.DueDate != null && t.DueDate < now && t.Status != WorkTaskStatus.Done && t.Status != WorkTaskStatus.Cancelled,
                t.TotalLoggedMinutes,
                t.EstimateHours,
                t.ColumnId,
                t.RowVersion
            })
            .ToListAsync(ct);

        var projectIds = rawItems.Select(x => x.ProjectId).Distinct().ToList();
        var inProgressColByProject = projectIds.Count == 0
            ? new Dictionary<Guid, Guid>()
            : (await _db.BoardColumns.AsNoTracking()
                .Where(c => projectIds.Contains(c.ProjectId) && c.ColumnCategory == ColumnCategory.InProgress)
                .OrderBy(c => c.SortOrder)
                .Select(c => new { c.ProjectId, c.Id })
                .ToListAsync(ct))
                .GroupBy(c => c.ProjectId)
                .ToDictionary(g => g.Key, g => g.First().Id);

        var items = rawItems.Select(t => new MyTaskItemDto(
            t.Id,
            t.WorkspaceId,
            t.WorkspaceName,
            t.ProjectId,
            t.ProjectName,
            t.ProjectKey,
            t.TaskCode,
            t.Title,
            t.TaskType,
            t.Priority,
            t.Status,
            t.DueDate,
            t.IsOverdue,
            t.TotalLoggedMinutes,
            t.EstimateHours,
            t.ColumnId,
            inProgressColByProject.TryGetValue(t.ProjectId, out var ipId) ? ipId : null,
            FractionalIndexHelper.ToBase64RowVersion(t.RowVersion))).ToList();

        return PagedResult<MyTaskItemDto>.Create(items, total, page, pageSize);
    }

    public async Task<WorkspaceSearchResultDto> SearchWorkspaceAsync(Guid userId, Guid workspaceId, string? q, CancellationToken ct = default)
    {
        var wsAccess = await _permissions.EnsureWorkspaceRoleAsync(userId, workspaceId, WorkspaceRole.Member, ct);
        var queryText = q?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(queryText))
        {
            return new WorkspaceSearchResultDto(queryText, [], [], []);
        }

        var isWsAdminOrOwner = wsAccess.Role is WorkspaceRole.Owner or WorkspaceRole.Admin;

        var accessibleProjectsQuery = _db.Projects.AsNoTracking().Where(p => p.WorkspaceId == workspaceId);
        if (!isWsAdminOrOwner)
        {
            accessibleProjectsQuery = accessibleProjectsQuery.Where(p =>
                p.Visibility == ProjectVisibility.Workspace || p.Members.Any(m => m.UserId == userId));
        }

        var accessibleProjectIds = await accessibleProjectsQuery.Select(p => p.Id).ToListAsync(ct);

        var pattern = $"%{queryText}%";

        var projects = await accessibleProjectsQuery
            .Where(p => EF.Functions.ILike(p.Name, pattern) || EF.Functions.ILike(p.ProjectKey, pattern))
            .Take(10)
            .Select(p => new SearchProjectHitDto(p.Id, p.Name, p.ProjectKey, p.Status))
            .ToListAsync(ct);

        var tasks = await _db.Tasks.AsNoTracking()
            .Where(t => accessibleProjectIds.Contains(t.ProjectId)
                        && (EF.Functions.ILike(t.TaskCode, pattern) || EF.Functions.ILike(t.Title, pattern) || (t.Description != null && EF.Functions.ILike(t.Description, pattern))))
            .OrderByDescending(t => t.UpdatedAt)
            .Take(20)
            .Select(t => new SearchTaskHitDto(t.Id, t.ProjectId, t.Project.ProjectKey, t.TaskCode, t.Title, t.Status, t.Priority))
            .ToListAsync(ct);

        var comments = await _db.TaskComments.AsNoTracking()
            .Where(c => accessibleProjectIds.Contains(c.Task.ProjectId) && EF.Functions.ILike(c.Content, pattern))
            .OrderByDescending(c => c.CreatedAt)
            .Take(15)
            .Select(c => new SearchCommentHitDto(
                c.Id, c.TaskId, c.Task.ProjectId, c.Task.TaskCode,
                c.Content.Length > 150 ? c.Content.Substring(0, 150) + "..." : c.Content,
                c.Author.FullName, c.CreatedAt))
            .ToListAsync(ct);

        return new WorkspaceSearchResultDto(queryText, projects, tasks, comments);
    }

    public async Task<ProjectOverviewReportDto> GetProjectOverviewAsync(Guid userId, Guid projectId, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.Viewer, requireWrite: false, ct);

        var now = DateTime.UtcNow;
        var tasks = await _db.Tasks.AsNoTracking().Where(t => t.ProjectId == projectId).ToListAsync(ct);
        var reviews = await _db.TaskReviews.AsNoTracking()
            .Where(r => r.Task.ProjectId == projectId && r.Decision != ReviewDecision.Pending)
            .ToListAsync(ct);

        var approved = reviews.Count(r => r.Decision == ReviewDecision.Approved);
        var rejected = reviews.Count(r => r.Decision == ReviewDecision.Rejected);
        var rejectionRate = reviews.Count > 0 ? Math.Round(rejected * 100m / reviews.Count, 2) : 0m;

        var byStatus = Enum.GetValues<WorkTaskStatus>()
            .Select(s => new StatusCountDto(s, tasks.Count(t => t.Status == s)))
            .ToList();

        return new ProjectOverviewReportDto(
            projectId,
            tasks.Count,
            tasks.Count(t => t.Status == WorkTaskStatus.Done),
            tasks.Count(t => t.Status == WorkTaskStatus.InReview),
            tasks.Count(t => t.DueDate != null && t.DueDate < now && t.Status != WorkTaskStatus.Done && t.Status != WorkTaskStatus.Cancelled),
            reviews.Count,
            approved,
            rejected,
            rejectionRate,
            Math.Round(tasks.Sum(t => t.EstimateHours ?? 0m), 2),
            Math.Round(tasks.Sum(t => t.TotalLoggedMinutes) / 60m, 2),
            byStatus);
    }

    public async Task<BurndownReportDto> GetBurndownAsync(Guid userId, Guid projectId, Guid? sprintId = null, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.Viewer, requireWrite: false, ct);

        var sprint = sprintId.HasValue
            ? await _db.Sprints.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sprintId.Value && s.ProjectId == projectId, ct)
            : await _db.Sprints.AsNoTracking()
                .Where(s => s.ProjectId == projectId && s.Status != SprintStatus.Planned)
                .OrderByDescending(s => s.Status == SprintStatus.Active)
                .ThenByDescending(s => s.EndDate)
                .FirstOrDefaultAsync(ct);

        if (sprint is null)
            throw new NotFoundException("Dự án chưa có Sprint Active hoặc Completed để vẽ biểu đồ Burn-down.");

        var snapshots = await _db.SprintDailySnapshots.AsNoTracking()
            .Where(s => s.SprintId == sprint.Id)
            .ToDictionaryAsync(s => s.SnapshotDate, ct);

        var totalDays = Math.Max(1, sprint.EndDate.DayNumber - sprint.StartDate.DayNumber);
        var points = new List<BurndownPointDto>();

        for (var day = sprint.StartDate; day <= sprint.EndDate; day = day.AddDays(1))
        {
            var elapsed = day.DayNumber - sprint.StartDate.DayNumber;
            var ideal = Math.Round(sprint.CommittedPoints * (1m - (decimal)elapsed / totalDays), 2);
            if (ideal < 0) ideal = 0;

            snapshots.TryGetValue(day, out var snap);
            points.Add(new BurndownPointDto(
                day,
                ideal,
                snap?.RemainingPoints,
                snap?.CompletedPoints,
                snap?.RemainingTasks,
                snap?.RemainingEstimateHours));
        }

        return new BurndownReportDto(
            sprint.Id, sprint.Name, sprint.Status,
            sprint.StartDate, sprint.EndDate, sprint.CommittedPoints, points);
    }

    public async Task<VelocityReportDto> GetVelocityAsync(Guid userId, Guid projectId, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.Viewer, requireWrite: false, ct);

        var sprints = await _db.Sprints.AsNoTracking()
            .Where(s => s.ProjectId == projectId && s.Status != SprintStatus.Planned)
            .OrderBy(s => s.StartDate)
            .Select(s => new VelocitySprintItemDto(
                s.Id, s.Name, s.Status, s.StartDate, s.EndDate, s.CommittedPoints, s.CompletedPoints))
            .ToListAsync(ct);

        var completed = sprints.Where(s => s.Status == SprintStatus.Completed).ToList();
        var avg = completed.Count > 0 ? Math.Round(completed.Average(s => s.CompletedPoints), 2) : 0m;

        return new VelocityReportDto(projectId, avg, sprints);
    }

    public async Task<WorkloadReportDto> GetWorkloadAsync(Guid userId, Guid projectId, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.Viewer, requireWrite: false, ct);

        var now = DateTime.UtcNow;
        var members = await _db.ProjectMembers.AsNoTracking()
            .Where(pm => pm.ProjectId == projectId)
            .Include(pm => pm.User)
            .OrderBy(pm => pm.Role)
            .ThenBy(pm => pm.User.FullName)
            .ToListAsync(ct);

        var tasks = await _db.Tasks.AsNoTracking()
            .Where(t => t.ProjectId == projectId && t.Status != WorkTaskStatus.Cancelled)
            .ToListAsync(ct);

        var memberWorkloads = members.Select(pm =>
        {
            var myTasks = tasks.Where(t => t.AssigneeId == pm.UserId).ToList();
            return new MemberWorkloadDto(
                new UserChipDto(pm.UserId, pm.User.FullName, pm.User.Email, pm.User.AvatarUrl),
                pm.Role,
                myTasks.Count,
                myTasks.Count(t => t.Status == WorkTaskStatus.Done),
                myTasks.Count(t => t.Status == WorkTaskStatus.InReview),
                myTasks.Count(t => t.DueDate != null && t.DueDate < now && t.Status != WorkTaskStatus.Done),
                Math.Round(myTasks.Sum(t => t.StoryPoints ?? 0m), 2),
                Math.Round(myTasks.Sum(t => t.EstimateHours ?? 0m), 2),
                Math.Round(myTasks.Sum(t => t.TotalLoggedMinutes) / 60m, 2));
        }).ToList();

        var unassigned = tasks.Count(t => t.AssigneeId == null);
        return new WorkloadReportDto(projectId, unassigned, memberWorkloads);
    }

    public async Task<ExportedFile> ExportProjectReportAsync(Guid userId, Guid projectId, string format, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.ProjectManager, requireWrite: false, ct);
        return await _exportService.ExportProjectReportAsync(projectId, format, ct);
    }
}
