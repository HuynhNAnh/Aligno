using System.Text.RegularExpressions;
using Aligno.Application.Common;
using Aligno.Application.DTOs.Workspaces;
using Aligno.Application.Interfaces;
using Aligno.Domain.Entities;
using Aligno.Domain.Enums;
using Aligno.Domain.Exceptions;
using Aligno.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.Services;

public class WorkspaceService
{
    private readonly AlignoDbContext _db;
    private readonly IPermissionService _permissions;
    private readonly INotificationDispatcher _notifications;
    private readonly ICurrentUserService _currentUser;

    public WorkspaceService(
        AlignoDbContext db,
        IPermissionService permissions,
        INotificationDispatcher notifications,
        ICurrentUserService currentUser)
    {
        _db = db;
        _permissions = permissions;
        _notifications = notifications;
        _currentUser = currentUser;
    }

    public async Task<List<WorkspaceDto>> GetMyWorkspacesAsync(Guid userId, CancellationToken ct = default)
    {
        var memberships = await _db.WorkspaceMembers.AsNoTracking()
            .Where(wm => wm.UserId == userId && wm.IsActive && !wm.Workspace.IsDeleted)
            .Include(wm => wm.Workspace).ThenInclude(w => w.Owner)
            .OrderByDescending(wm => wm.Workspace.CreatedAt)
            .ToListAsync(ct);

        var wsIds = memberships.Select(m => m.WorkspaceId).ToList();
        var memberCounts = await _db.WorkspaceMembers.AsNoTracking()
            .Where(m => wsIds.Contains(m.WorkspaceId) && m.IsActive)
            .GroupBy(m => m.WorkspaceId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        var projectCounts = await _db.Projects.AsNoTracking()
            .Where(p => wsIds.Contains(p.WorkspaceId))
            .GroupBy(p => p.WorkspaceId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        return memberships.Select(m => new WorkspaceDto(
            m.Workspace.Id,
            m.Workspace.Name,
            m.Workspace.Slug,
            m.Workspace.Description,
            m.Workspace.LogoUrl,
            m.Workspace.OwnerId,
            m.Workspace.Owner.FullName,
            m.Role,
            memberCounts.GetValueOrDefault(m.WorkspaceId),
            projectCounts.GetValueOrDefault(m.WorkspaceId),
            m.Workspace.CreatedAt)).ToList();
    }

    public async Task<WorkspaceDto> CreateWorkspaceAsync(Guid userId, CreateWorkspaceRequest req, CancellationToken ct = default)
    {
        var slug = string.IsNullOrWhiteSpace(req.Slug)
            ? GenerateSlug(req.Name)
            : req.Slug.Trim().ToLowerInvariant();

        if (await _db.Workspaces.IgnoreQueryFilters().AnyAsync(w => w.Slug == slug, ct))
        {
            slug = $"{slug}-{Random.Shared.Next(1000, 9999)}";
        }

        var now = DateTime.UtcNow;
        var workspace = new Workspace
        {
            Name = req.Name.Trim(),
            Slug = slug,
            Description = req.Description?.Trim(),
            LogoUrl = req.LogoUrl?.Trim(),
            OwnerId = userId,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.Workspaces.Add(workspace);
        _db.WorkspaceMembers.Add(new WorkspaceMember
        {
            Workspace = workspace,
            UserId = userId,
            Role = WorkspaceRole.Owner,
            IsActive = true,
            JoinedAt = now
        });

        await _db.SaveChangesAsync(ct);
        return await GetWorkspaceDetailAsync(userId, workspace.Id, ct);
    }

    public async Task<WorkspaceDto> GetWorkspaceDetailAsync(Guid userId, Guid workspaceId, CancellationToken ct = default)
    {
        var access = await _permissions.EnsureWorkspaceRoleAsync(userId, workspaceId, WorkspaceRole.Member, ct);
        var ownerName = await _db.Users.AsNoTracking()
            .Where(u => u.Id == access.Workspace.OwnerId)
            .Select(u => u.FullName)
            .FirstAsync(ct);

        var memberCount = await _db.WorkspaceMembers.AsNoTracking().CountAsync(m => m.WorkspaceId == workspaceId && m.IsActive, ct);
        var projectCount = await _db.Projects.AsNoTracking().CountAsync(p => p.WorkspaceId == workspaceId, ct);

        return new WorkspaceDto(
            access.Workspace.Id,
            access.Workspace.Name,
            access.Workspace.Slug,
            access.Workspace.Description,
            access.Workspace.LogoUrl,
            access.Workspace.OwnerId,
            ownerName,
            access.Role,
            memberCount,
            projectCount,
            access.Workspace.CreatedAt);
    }

    public async Task<WorkspaceDto> UpdateWorkspaceAsync(Guid userId, Guid workspaceId, UpdateWorkspaceRequest req, CancellationToken ct = default)
    {
        var access = await _permissions.EnsureWorkspaceRoleAsync(userId, workspaceId, WorkspaceRole.Admin, ct);
        access.Workspace.Name = req.Name.Trim();
        access.Workspace.Description = req.Description?.Trim();
        access.Workspace.LogoUrl = req.LogoUrl?.Trim();
        await _db.SaveChangesAsync(ct);
        return await GetWorkspaceDetailAsync(userId, workspaceId, ct);
    }

    public async Task TransferOwnershipAsync(Guid userId, Guid workspaceId, TransferOwnershipRequest req, CancellationToken ct = default)
    {
        var access = await _permissions.EnsureWorkspaceRoleAsync(userId, workspaceId, WorkspaceRole.Owner, ct);
        if (req.NewOwnerUserId == userId)
        {
            throw new ValidationAppException("Bạn đã là Chủ sở hữu của Workspace này.");
        }

        var targetMember = await _db.WorkspaceMembers
            .FirstOrDefaultAsync(m => m.WorkspaceId == workspaceId && m.UserId == req.NewOwnerUserId && m.IsActive, ct)
            ?? throw new NotFoundException("Người nhận quyền sở hữu không phải thành viên hoạt động của Workspace.");

        var currentOwnerMember = await _db.WorkspaceMembers
            .FirstAsync(m => m.WorkspaceId == workspaceId && m.UserId == userId, ct);

        access.Workspace.OwnerId = req.NewOwnerUserId;
        targetMember.Role = WorkspaceRole.Owner;
        currentOwnerMember.Role = WorkspaceRole.Admin;

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = workspaceId,
            ActorId = userId,
            ActionType = "WORKSPACE_OWNERSHIP_TRANSFERRED",
            OldValueJson = $"{{\"ownerId\":\"{userId}\"}}",
            NewValueJson = $"{{\"ownerId\":\"{req.NewOwnerUserId}\"}}"
        });

        await _db.SaveChangesAsync(ct);
    }

    public async Task DeleteWorkspaceAsync(Guid userId, Guid workspaceId, CancellationToken ct = default)
    {
        var access = await _permissions.EnsureWorkspaceRoleAsync(userId, workspaceId, WorkspaceRole.Owner, ct);
        var now = DateTime.UtcNow;
        access.Workspace.IsDeleted = true;
        access.Workspace.DeletedAt = now;

        _db.SystemAuditLogs.Add(new SystemAuditLog
        {
            ActorId = userId,
            Action = "WORKSPACE_DELETED",
            TargetEntity = "Workspace",
            TargetEntityId = workspaceId.ToString(),
            IpAddress = _currentUser.IpAddress,
            UserAgent = _currentUser.UserAgent
        });

        await _db.SaveChangesAsync(ct);
    }

    public async Task<List<WorkspaceMemberDto>> GetMembersAsync(Guid userId, Guid workspaceId, CancellationToken ct = default)
    {
        await _permissions.EnsureWorkspaceRoleAsync(userId, workspaceId, WorkspaceRole.Member, ct);

        return await _db.WorkspaceMembers.AsNoTracking()
            .Where(m => m.WorkspaceId == workspaceId && m.IsActive)
            .Include(m => m.User)
            .OrderBy(m => m.Role)
            .ThenBy(m => m.User.FullName)
            .Select(m => new WorkspaceMemberDto(
                m.UserId,
                m.User.Email,
                m.User.FullName,
                m.User.AvatarUrl,
                m.User.JobTitle,
                m.Role,
                m.IsActive,
                m.JoinedAt))
            .ToListAsync(ct);
    }

    public async Task<WorkspaceMemberDto> UpdateMemberRoleAsync(
        Guid actorId,
        Guid workspaceId,
        Guid targetUserId,
        UpdateWorkspaceMemberRoleRequest req,
        CancellationToken ct = default)
    {
        var access = await _permissions.EnsureWorkspaceRoleAsync(actorId, workspaceId, WorkspaceRole.Admin, ct);

        if (req.Role == WorkspaceRole.Owner && access.Role != WorkspaceRole.Owner)
        {
            throw new ForbiddenException("Chỉ Chủ sở hữu Workspace mới được cấp vai trò Owner.");
        }

        var member = await _db.WorkspaceMembers
            .Include(m => m.User)
            .FirstOrDefaultAsync(m => m.WorkspaceId == workspaceId && m.UserId == targetUserId && m.IsActive, ct)
            ?? throw new NotFoundException("Không tìm thấy thành viên trong Workspace.");

        // BR-01: Must always have at least 1 Owner
        if (member.Role == WorkspaceRole.Owner && req.Role != WorkspaceRole.Owner)
        {
            var ownerCount = await _db.WorkspaceMembers
                .CountAsync(m => m.WorkspaceId == workspaceId && m.IsActive && m.Role == WorkspaceRole.Owner, ct);

            if (ownerCount <= 1)
            {
                throw new ConflictException(
                    "Không thể hạ quyền Owner cuối cùng của Workspace. Hãy chuyển nhượng quyền sở hữu trước (BR-01).",
                    ErrorCodes.LastWorkspaceOwner);
            }
        }

        member.Role = req.Role;
        await _db.SaveChangesAsync(ct);

        return new WorkspaceMemberDto(
            member.UserId, member.User.Email, member.User.FullName,
            member.User.AvatarUrl, member.User.JobTitle, member.Role, member.IsActive, member.JoinedAt);
    }

    public async Task RemoveMemberAsync(Guid actorId, Guid workspaceId, Guid targetUserId, CancellationToken ct = default)
    {
        var access = await _permissions.EnsureWorkspaceRoleAsync(actorId, workspaceId, WorkspaceRole.Admin, ct);

        var member = await _db.WorkspaceMembers
            .Include(m => m.User)
            .FirstOrDefaultAsync(m => m.WorkspaceId == workspaceId && m.UserId == targetUserId && m.IsActive, ct)
            ?? throw new NotFoundException("Không tìm thấy thành viên trong Workspace.");

        if (member.Role == WorkspaceRole.Owner)
        {
            if (access.Role != WorkspaceRole.Owner)
            {
                throw new ForbiddenException("Admin không có quyền gỡ Workspace Owner.");
            }

            var ownerCount = await _db.WorkspaceMembers
                .CountAsync(m => m.WorkspaceId == workspaceId && m.IsActive && m.Role == WorkspaceRole.Owner, ct);

            if (ownerCount <= 1)
            {
                throw new ConflictException(
                    "Không thể gỡ Owner cuối cùng của Workspace (BR-01).",
                    ErrorCodes.LastWorkspaceOwner);
            }
        }

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        member.IsActive = false;

        var projectIds = await _db.Projects
            .Where(p => p.WorkspaceId == workspaceId)
            .Select(p => p.Id)
            .ToListAsync(ct);

        // BR-10: Unassign unfinished tasks in all workspace projects, keep past TimeLogs & ActivityLogs
        var affectedTasks = await _db.Tasks
            .Where(t => projectIds.Contains(t.ProjectId)
                        && t.AssigneeId == targetUserId
                        && t.Status != WorkTaskStatus.Done
                        && t.Status != WorkTaskStatus.Cancelled)
            .ToListAsync(ct);

        foreach (var task in affectedTasks)
        {
            task.AssigneeId = null;
        }

        await _db.ProjectMembers
            .Where(pm => projectIds.Contains(pm.ProjectId) && pm.UserId == targetUserId)
            .ExecuteDeleteAsync(ct);

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = workspaceId,
            ActorId = actorId,
            ActionType = "WORKSPACE_MEMBER_REMOVED",
            NewValueJson = $"{{\"removedUserId\":\"{targetUserId}\",\"unassignedTaskCount\":{affectedTasks.Count}}}"
        });

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        // Notify PMs of affected projects
        var affectedProjectIds = affectedTasks.Select(t => t.ProjectId).Distinct().ToList();
        if (affectedProjectIds.Count > 0)
        {
            var pmLinks = await _db.ProjectMembers.AsNoTracking()
                .Where(pm => affectedProjectIds.Contains(pm.ProjectId) && pm.Role == ProjectRole.ProjectManager)
                .ToListAsync(ct);

            foreach (var pm in pmLinks)
            {
                var count = affectedTasks.Count(t => t.ProjectId == pm.ProjectId);
                await _notifications.NotifyAsync(
                    pm.UserId,
                    NotificationEventType.TaskAssigned,
                    "Công việc chuyển về Chưa phân công (Unassigned)",
                    $"{member.User.FullName} đã rời Workspace. {count} công việc chưa hoàn thành đã được chuyển sang Unassigned.",
                    $"/projects/{pm.ProjectId}/board",
                    workspaceId,
                    pm.ProjectId,
                    null,
                    ct);
            }
        }
    }

    private static string GenerateSlug(string name)
    {
        var clean = Regex.Replace(name.ToLowerInvariant().Trim(), @"[^a-z0-9]+", "-").Trim('-');
        return string.IsNullOrWhiteSpace(clean) ? $"ws-{Guid.NewGuid().ToString("N")[..8]}" : clean[..Math.Min(clean.Length, 80)];
    }
}
