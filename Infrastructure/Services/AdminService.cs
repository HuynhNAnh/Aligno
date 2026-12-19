using System.Text.Json;
using Aligno.Application.Common;
using Aligno.Application.DTOs.Admin;
using Aligno.Application.Interfaces;
using Aligno.Domain.Entities;
using Aligno.Domain.Enums;
using Aligno.Domain.Exceptions;
using Aligno.Infrastructure.Persistence;
using Aligno.Infrastructure.Realtime;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.Services;

public class AdminService
{
    private readonly AlignoDbContext _db;
    private readonly IPermissionService _permissions;
    private readonly IRealtimeNotifier _realtime;
    private readonly IFileStorageService _storage;
    private readonly PresenceTracker _presence;
    private readonly ICurrentUserService _currentUser;

    public AdminService(
        AlignoDbContext db,
        IPermissionService permissions,
        IRealtimeNotifier realtime,
        IFileStorageService storage,
        PresenceTracker presence,
        ICurrentUserService currentUser)
    {
        _db = db;
        _permissions = permissions;
        _realtime = realtime;
        _storage = storage;
        _presence = presence;
        _currentUser = currentUser;
    }

    public async Task<AdminDashboardDto> GetDashboardAsync(Guid actorId, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        var sevenDaysAgo = DateTime.UtcNow.AddDays(-7);

        var totalUsers = await _db.Users.AsNoTracking().CountAsync(ct);
        var activeUsers = await _db.Users.AsNoTracking().CountAsync(u => u.Status == UserStatus.Active, ct);
        var pendingUsers = await _db.Users.AsNoTracking().CountAsync(u => u.Status == UserStatus.PendingVerification, ct);
        var suspendedUsers = await _db.Users.AsNoTracking().CountAsync(u => u.Status == UserStatus.Suspended, ct);
        var totalSystemAdmins = await _db.Users.AsNoTracking()
            .CountAsync(u => u.SystemRole == SystemRole.SystemAdmin && u.Status == UserStatus.Active, ct);

        var totalWorkspaces = await _db.Workspaces.AsNoTracking().CountAsync(ct);
        var deletedWorkspaces = await _db.Workspaces.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(w => w.IsDeleted, ct);

        var totalProjects = await _db.Projects.AsNoTracking().CountAsync(ct);
        var activeProjects = await _db.Projects.AsNoTracking().CountAsync(p => p.Status == ProjectStatus.Active, ct);
        var archivedProjects = await _db.Projects.AsNoTracking().CountAsync(p => p.Status == ProjectStatus.Archived, ct);
        var deletedProjects = await _db.Projects.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(p => p.IsDeleted, ct);

        var totalTasks = await _db.Tasks.AsNoTracking().CountAsync(ct);
        var totalTimeLogs = await _db.TimeLogs.AsNoTracking().CountAsync(ct);

        var newUsersLast7Days = await _db.Users.AsNoTracking()
            .CountAsync(u => u.CreatedAt >= sevenDaysAgo, ct);
        var tasksCompletedLast7Days = await _db.Tasks.AsNoTracking()
            .CountAsync(t => t.Status == WorkTaskStatus.Done && t.CompletedAt != null && t.CompletedAt >= sevenDaysAgo, ct);

        return new AdminDashboardDto(
            totalUsers, activeUsers, pendingUsers, suspendedUsers, totalSystemAdmins,
            totalWorkspaces, deletedWorkspaces,
            totalProjects, activeProjects, archivedProjects, deletedProjects,
            totalTasks, totalTimeLogs,
            newUsersLast7Days, tasksCompletedLast7Days,
            _presence.GetTotalActiveConnections(),
            _storage.CalculateTotalStorageBytes());
    }

    public async Task<PagedResult<AdminUserDto>> GetUsersAsync(
        Guid actorId,
        string? search = null,
        UserStatus? status = null,
        SystemRole? role = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(u => EF.Functions.ILike(u.Email, pattern) || EF.Functions.ILike(u.FullName, pattern));
        }
        if (status.HasValue) query = query.Where(u => u.Status == status.Value);
        if (role.HasValue) query = query.Where(u => u.SystemRole == role.Value);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(u => u.SystemRole)
            .ThenByDescending(u => u.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(u => new AdminUserDto(
                u.Id, u.Email, u.FullName, u.JobTitle, u.SystemRole, u.Status,
                u.EmailVerifiedAt, u.LastLoginAt, u.CreatedAt,
                u.WorkspaceMemberships.Count(wm => wm.IsActive && !wm.Workspace.IsDeleted)))
            .ToListAsync(ct);

        return PagedResult<AdminUserDto>.Create(items, total, page, pageSize);
    }

    public async Task<AdminUserDetailDto> GetUserDetailAsync(Guid actorId, Guid targetUserId, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        var user = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == targetUserId, ct)
            ?? throw new NotFoundException("Không tìm thấy tài khoản người dùng.");

        var now = DateTime.UtcNow;
        var activeSessions = await _db.RefreshTokens.AsNoTracking()
            .CountAsync(rt => rt.UserId == targetUserId && rt.RevokedAt == null && rt.ExpiresAt > now, ct);

        var assignedTasks = await _db.Tasks.AsNoTracking()
            .CountAsync(t => t.AssigneeId == targetUserId && t.Status != WorkTaskStatus.Cancelled, ct);

        var workspaces = await _db.WorkspaceMembers.IgnoreQueryFilters().AsNoTracking()
            .Where(wm => wm.UserId == targetUserId && wm.IsActive)
            .Include(wm => wm.Workspace)
            .OrderBy(wm => wm.Workspace.IsDeleted)
            .ThenByDescending(wm => wm.JoinedAt)
            .Select(wm => new AdminUserWorkspaceItemDto(
                wm.WorkspaceId,
                wm.Workspace.Name,
                wm.Role,
                wm.Workspace.IsDeleted,
                wm.JoinedAt))
            .ToListAsync(ct);

        return new AdminUserDetailDto(
            user.Id, user.Email, user.FullName, user.JobTitle, user.TimeZone,
            user.SystemRole, user.Status, user.EmailVerifiedAt, user.LastLoginAt, user.CreatedAt,
            activeSessions, assignedTasks, workspaces);
    }

    public async Task<AdminUserDto> UpdateUserStatusAsync(Guid actorId, Guid targetUserId, UpdateUserStatusRequest req, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        if (actorId == targetUserId)
            throw new ValidationAppException("Bạn không thể tự thay đổi trạng thái tài khoản của chính mình.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == targetUserId, ct)
                   ?? throw new NotFoundException("Không tìm thấy tài khoản người dùng.");

        // BR-ADMIN-01: Never lock/deactivate the last remaining active SystemAdmin
        if (user.SystemRole == SystemRole.SystemAdmin && user.Status == UserStatus.Active && req.Status != UserStatus.Active)
        {
            var otherActiveAdmins = await _db.Users.AsNoTracking()
                .CountAsync(u => u.Id != targetUserId && u.SystemRole == SystemRole.SystemAdmin && u.Status == UserStatus.Active, ct);
            if (otherActiveAdmins == 0)
            {
                throw new ValidationAppException("Không thể khóa Quản trị viên Hệ thống đang hoạt động cuối cùng (BR-ADMIN-01).");
            }
        }

        var oldStatus = user.Status;
        var now = DateTime.UtcNow;
        user.Status = req.Status;

        if (req.Status == UserStatus.Active && user.EmailVerifiedAt is null)
        {
            user.EmailVerifiedAt = now;
        }

        if (req.Status == UserStatus.Suspended)
        {
            // Revoke all refresh tokens immediately
            await _db.RefreshTokens
                .Where(rt => rt.UserId == targetUserId && rt.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(rt => rt.RevokedAt, now), ct);
        }

        _db.SystemAuditLogs.Add(new SystemAuditLog
        {
            ActorId = actorId,
            Action = req.Status == UserStatus.Suspended ? "USER_SUSPENDED" : "USER_STATUS_UPDATED",
            TargetEntity = "User",
            TargetEntityId = targetUserId.ToString(),
            IpAddress = _currentUser.IpAddress,
            UserAgent = _currentUser.UserAgent,
            MetadataJson = JsonSerializer.Serialize(new
            {
                targetEmail = user.Email,
                oldStatus = oldStatus.ToString(),
                newStatus = req.Status.ToString(),
                reason = req.Reason?.Trim()
            })
        });

        await _db.SaveChangesAsync(ct);

        // Immediately evict ActiveUserCheckMiddleware cache
        _permissions.InvalidateUserStatusCache(targetUserId);

        if (req.Status == UserStatus.Suspended)
        {
            await _realtime.SendToUserAsync(targetUserId, "ForceLogout", new
            {
                reason = "ACCOUNT_SUSPENDED",
                detail = string.IsNullOrWhiteSpace(req.Reason)
                    ? "Tài khoản của bạn đã bị quản trị viên khóa."
                    : $"Tài khoản của bạn đã bị khóa. Lý do: {req.Reason.Trim()}"
            }, ct);
        }

        var wsCount = await _db.WorkspaceMembers.AsNoTracking()
            .CountAsync(wm => wm.UserId == targetUserId && wm.IsActive && !wm.Workspace.IsDeleted, ct);
        return new AdminUserDto(
            user.Id, user.Email, user.FullName, user.JobTitle, user.SystemRole, user.Status,
            user.EmailVerifiedAt, user.LastLoginAt, user.CreatedAt, wsCount);
    }

    public async Task<AdminUserDto> UpdateUserRoleAsync(Guid actorId, Guid targetUserId, UpdateUserRoleRequest req, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        if (actorId == targetUserId)
            throw new ValidationAppException("Bạn không thể tự thay đổi vai trò SystemAdmin của chính mình.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == targetUserId, ct)
                   ?? throw new NotFoundException("Không tìm thấy tài khoản người dùng.");

        if (req.SystemRole == SystemRole.SystemAdmin && user.Status == UserStatus.Suspended)
            throw new ValidationAppException("Không thể cấp quyền SystemAdmin cho tài khoản đang bị khóa.");

        // BR-ADMIN-01: Never demote the last remaining active SystemAdmin
        if (user.SystemRole == SystemRole.SystemAdmin && req.SystemRole != SystemRole.SystemAdmin)
        {
            var otherActiveAdmins = await _db.Users.AsNoTracking()
                .CountAsync(u => u.Id != targetUserId && u.SystemRole == SystemRole.SystemAdmin && u.Status == UserStatus.Active, ct);
            if (otherActiveAdmins == 0)
            {
                throw new ValidationAppException("Không thể hạ quyền Quản trị viên Hệ thống đang hoạt động cuối cùng (BR-ADMIN-01).");
            }
        }

        var oldRole = user.SystemRole;
        if (oldRole != req.SystemRole)
        {
            user.SystemRole = req.SystemRole;

            _db.SystemAuditLogs.Add(new SystemAuditLog
            {
                ActorId = actorId,
                Action = "USER_ROLE_UPDATED",
                TargetEntity = "User",
                TargetEntityId = targetUserId.ToString(),
                IpAddress = _currentUser.IpAddress,
                UserAgent = _currentUser.UserAgent,
                MetadataJson = JsonSerializer.Serialize(new
                {
                    targetEmail = user.Email,
                    oldRole = oldRole.ToString(),
                    newRole = req.SystemRole.ToString(),
                    reason = req.Reason?.Trim()
                })
            });

            await _db.SaveChangesAsync(ct);
        }

        var wsCount = await _db.WorkspaceMembers.AsNoTracking()
            .CountAsync(wm => wm.UserId == targetUserId && wm.IsActive && !wm.Workspace.IsDeleted, ct);
        return new AdminUserDto(
            user.Id, user.Email, user.FullName, user.JobTitle, user.SystemRole, user.Status,
            user.EmailVerifiedAt, user.LastLoginAt, user.CreatedAt, wsCount);
    }

    public async Task<PagedResult<AdminWorkspaceDto>> GetWorkspacesAsync(
        Guid actorId,
        string? search = null,
        string? status = "all",
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Workspaces.IgnoreQueryFilters().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(w =>
                EF.Functions.ILike(w.Name, pattern) ||
                EF.Functions.ILike(w.Slug, pattern) ||
                EF.Functions.ILike(w.Owner.Email, pattern) ||
                EF.Functions.ILike(w.Owner.FullName, pattern));
        }

        var normalizedStatus = (status ?? "all").Trim().ToLowerInvariant();
        if (normalizedStatus == "active") query = query.Where(w => !w.IsDeleted);
        else if (normalizedStatus == "deleted") query = query.Where(w => w.IsDeleted);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(w => w.IsDeleted)
            .ThenByDescending(w => w.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(w => new AdminWorkspaceDto(
                w.Id, w.Name, w.Slug, w.OwnerId, w.Owner.Email, w.Owner.FullName,
                w.Members.Count(m => m.IsActive),
                w.Projects.Count(p => !p.IsDeleted),
                w.IsDeleted,
                w.CreatedAt))
            .ToListAsync(ct);

        return PagedResult<AdminWorkspaceDto>.Create(items, total, page, pageSize);
    }

    public async Task<AdminWorkspaceDetailDto> GetWorkspaceDetailAsync(Guid actorId, Guid workspaceId, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        var ws = await _db.Workspaces.IgnoreQueryFilters().AsNoTracking()
            .Include(w => w.Owner)
            .FirstOrDefaultAsync(w => w.Id == workspaceId, ct)
            ?? throw new NotFoundException("Không tìm thấy Workspace / Team.");

        var members = await _db.WorkspaceMembers.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.WorkspaceId == workspaceId && m.IsActive)
            .Include(m => m.User)
            .OrderBy(m => m.Role)
            .ThenBy(m => m.User.FullName)
            .Select(m => new AdminWorkspaceMemberItemDto(
                m.UserId, m.User.FullName, m.User.Email, m.Role, m.User.Status, m.JoinedAt))
            .ToListAsync(ct);

        var projects = await _db.Projects.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.WorkspaceId == workspaceId)
            .OrderBy(p => p.IsDeleted)
            .ThenByDescending(p => p.CreatedAt)
            .Select(p => new AdminWorkspaceProjectItemDto(
                p.Id, p.Name, p.ProjectKey, p.Status, p.Visibility,
                p.Members.Count,
                p.Tasks.Count(t => !t.IsDeleted),
                p.IsDeleted,
                p.CreatedAt))
            .ToListAsync(ct);

        return new AdminWorkspaceDetailDto(
            ws.Id, ws.Name, ws.Slug, ws.Description,
            ws.OwnerId, ws.Owner.Email, ws.Owner.FullName,
            ws.IsDeleted, ws.DeletedAt, ws.CreatedAt,
            members, projects);
    }

    public async Task<AdminWorkspaceDetailDto> TransferWorkspaceOwnershipAsync(
        Guid actorId,
        Guid workspaceId,
        AdminTransferWorkspaceOwnerRequest req,
        CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        var ws = await _db.Workspaces.IgnoreQueryFilters()
            .FirstOrDefaultAsync(w => w.Id == workspaceId, ct)
            ?? throw new NotFoundException("Không tìm thấy Workspace / Team.");

        if (ws.IsDeleted)
            throw new ValidationAppException("Không thể chuyển quyền Owner cho Workspace đã xóa mềm. Hãy khôi phục trước.");

        if (ws.OwnerId == req.NewOwnerUserId)
            throw new ValidationAppException("Thành viên được chọn hiện đã là Chủ sở hữu (Owner) của Workspace này.");

        var targetMember = await _db.WorkspaceMembers
            .Include(m => m.User)
            .FirstOrDefaultAsync(m => m.WorkspaceId == workspaceId && m.UserId == req.NewOwnerUserId && m.IsActive, ct)
            ?? throw new ValidationAppException("Thành viên nhận quyền phải đang là thành viên hoạt động của Workspace này.");

        if (targetMember.User.Status != UserStatus.Active)
            throw new ValidationAppException("Tài khoản nhận quyền Owner phải ở trạng thái Active.");

        var oldOwnerId = ws.OwnerId;

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            var oldOwnerMember = await _db.WorkspaceMembers
                .FirstOrDefaultAsync(m => m.WorkspaceId == workspaceId && m.UserId == oldOwnerId && m.IsActive, ct);

            if (oldOwnerMember is not null)
            {
                oldOwnerMember.Role = WorkspaceRole.Admin;
            }

            targetMember.Role = WorkspaceRole.Owner;
            ws.OwnerId = req.NewOwnerUserId;

            _db.SystemAuditLogs.Add(new SystemAuditLog
            {
                ActorId = actorId,
                Action = "ADMIN_WORKSPACE_OWNER_TRANSFERRED",
                TargetEntity = "Workspace",
                TargetEntityId = workspaceId.ToString(),
                IpAddress = _currentUser.IpAddress,
                UserAgent = _currentUser.UserAgent,
                MetadataJson = JsonSerializer.Serialize(new
                {
                    workspaceName = ws.Name,
                    oldOwnerId,
                    newOwnerId = req.NewOwnerUserId,
                    newOwnerEmail = targetMember.User.Email,
                    reason = req.Reason?.Trim()
                })
            });

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }

        return await GetWorkspaceDetailAsync(actorId, workspaceId, ct);
    }

    public async Task SoftDeleteWorkspaceAsync(
        Guid actorId,
        Guid workspaceId,
        AdminDeleteWorkspaceRequest? req,
        CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        var ws = await _db.Workspaces.IgnoreQueryFilters()
            .FirstOrDefaultAsync(w => w.Id == workspaceId, ct)
            ?? throw new NotFoundException("Không tìm thấy Workspace / Team.");

        if (ws.IsDeleted)
            throw new ConflictException("Workspace này đã ở trạng thái xóa mềm.");

        ws.IsDeleted = true;
        ws.DeletedAt = DateTime.UtcNow;

        _db.SystemAuditLogs.Add(new SystemAuditLog
        {
            ActorId = actorId,
            Action = "ADMIN_WORKSPACE_DELETED",
            TargetEntity = "Workspace",
            TargetEntityId = workspaceId.ToString(),
            IpAddress = _currentUser.IpAddress,
            UserAgent = _currentUser.UserAgent,
            MetadataJson = JsonSerializer.Serialize(new
            {
                workspaceName = ws.Name,
                slug = ws.Slug,
                reason = req?.Reason?.Trim()
            })
        });

        await _db.SaveChangesAsync(ct);
    }

    public async Task RestoreWorkspaceAsync(Guid actorId, Guid workspaceId, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        var ws = await _db.Workspaces.IgnoreQueryFilters()
            .FirstOrDefaultAsync(w => w.Id == workspaceId, ct)
            ?? throw new NotFoundException("Không tìm thấy Workspace / Team.");

        if (!ws.IsDeleted)
            throw new ConflictException("Workspace này đang hoạt động, không cần khôi phục.");

        ws.IsDeleted = false;
        ws.DeletedAt = null;

        _db.SystemAuditLogs.Add(new SystemAuditLog
        {
            ActorId = actorId,
            Action = "ADMIN_WORKSPACE_RESTORED",
            TargetEntity = "Workspace",
            TargetEntityId = workspaceId.ToString(),
            IpAddress = _currentUser.IpAddress,
            UserAgent = _currentUser.UserAgent,
            MetadataJson = JsonSerializer.Serialize(new
            {
                workspaceName = ws.Name,
                slug = ws.Slug
            })
        });

        await _db.SaveChangesAsync(ct);
    }

    public async Task<PagedResult<SystemAuditLogDto>> GetAuditLogsAsync(
        Guid actorId,
        string? action = null,
        Guid? filterActorId = null,
        DateTime? from = null,
        DateTime? to = null,
        int page = 1,
        int pageSize = 50,
        CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.SystemAuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(action))
        {
            var pattern = $"%{action.Trim()}%";
            query = query.Where(a =>
                EF.Functions.ILike(a.Action, pattern) ||
                (a.TargetEntity != null && EF.Functions.ILike(a.TargetEntity, pattern)) ||
                (a.Actor != null && EF.Functions.ILike(a.Actor.Email, pattern)));
        }
        if (filterActorId.HasValue) query = query.Where(a => a.ActorId == filterActorId.Value);
        if (from.HasValue)
        {
            var utcFrom = from.Value.Kind == DateTimeKind.Utc ? from.Value : DateTime.SpecifyKind(from.Value, DateTimeKind.Utc);
            query = query.Where(a => a.CreatedAt >= utcFrom);
        }
        if (to.HasValue)
        {
            var utcTo = to.Value.Kind == DateTimeKind.Utc ? to.Value : DateTime.SpecifyKind(to.Value, DateTimeKind.Utc);
            query = query.Where(a => a.CreatedAt <= utcTo);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(a => a.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new SystemAuditLogDto(
                a.Id, a.ActorId, a.Actor != null ? a.Actor.Email : null,
                a.Action, a.TargetEntity, a.TargetEntityId,
                a.IpAddress, a.UserAgent, a.MetadataJson, a.CreatedAt))
            .ToListAsync(ct);

        return PagedResult<SystemAuditLogDto>.Create(items, total, page, pageSize);
    }
}
