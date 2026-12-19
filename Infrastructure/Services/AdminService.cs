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

        var totalUsers = await _db.Users.AsNoTracking().CountAsync(ct);
        var activeUsers = await _db.Users.AsNoTracking().CountAsync(u => u.Status == UserStatus.Active, ct);
        var pendingUsers = await _db.Users.AsNoTracking().CountAsync(u => u.Status == UserStatus.PendingVerification, ct);
        var suspendedUsers = await _db.Users.AsNoTracking().CountAsync(u => u.Status == UserStatus.Suspended, ct);

        var totalWorkspaces = await _db.Workspaces.AsNoTracking().CountAsync(ct);
        var totalProjects = await _db.Projects.AsNoTracking().CountAsync(ct);
        var activeProjects = await _db.Projects.AsNoTracking().CountAsync(p => p.Status == ProjectStatus.Active, ct);
        var archivedProjects = await _db.Projects.AsNoTracking().CountAsync(p => p.Status == ProjectStatus.Archived, ct);
        var totalTasks = await _db.Tasks.AsNoTracking().CountAsync(ct);
        var totalTimeLogs = await _db.TimeLogs.AsNoTracking().CountAsync(ct);

        return new AdminDashboardDto(
            totalUsers, activeUsers, pendingUsers, suspendedUsers,
            totalWorkspaces, totalProjects, activeProjects, archivedProjects,
            totalTasks, totalTimeLogs,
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
            .OrderByDescending(u => u.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(u => new AdminUserDto(
                u.Id, u.Email, u.FullName, u.JobTitle, u.SystemRole, u.Status,
                u.EmailVerifiedAt, u.LastLoginAt, u.CreatedAt,
                u.WorkspaceMemberships.Count(wm => wm.IsActive)))
            .ToListAsync(ct);

        return PagedResult<AdminUserDto>.Create(items, total, page, pageSize);
    }

    public async Task<AdminUserDto> UpdateUserStatusAsync(Guid actorId, Guid targetUserId, UpdateUserStatusRequest req, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        if (actorId == targetUserId)
            throw new ValidationAppException("Bạn không thể tự thay đổi trạng thái tài khoản của chính mình.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == targetUserId, ct)
                   ?? throw new NotFoundException("Không tìm thấy tài khoản người dùng.");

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
            MetadataJson = JsonSerializer.Serialize(new { oldStatus = oldStatus.ToString(), newStatus = req.Status.ToString(), req.Reason })
        });

        await _db.SaveChangesAsync(ct);

        // Immediately evict ActiveUserCheckMiddleware cache
        _permissions.InvalidateUserStatusCache(targetUserId);

        if (req.Status == UserStatus.Suspended)
        {
            await _realtime.SendToUserAsync(targetUserId, "ForceLogout", new
            {
                reason = "ACCOUNT_SUSPENDED",
                detail = req.Reason ?? "Tài khoản của bạn đã bị quản trị viên khóa."
            }, ct);
        }

        var wsCount = await _db.WorkspaceMembers.AsNoTracking().CountAsync(wm => wm.UserId == targetUserId && wm.IsActive, ct);
        return new AdminUserDto(
            user.Id, user.Email, user.FullName, user.JobTitle, user.SystemRole, user.Status,
            user.EmailVerifiedAt, user.LastLoginAt, user.CreatedAt, wsCount);
    }

    public async Task<PagedResult<AdminWorkspaceDto>> GetWorkspacesAsync(
        Guid actorId,
        string? search = null,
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
            query = query.Where(w => EF.Functions.ILike(w.Name, pattern) || EF.Functions.ILike(w.Slug, pattern));
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(w => w.CreatedAt)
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
            query = query.Where(a => EF.Functions.ILike(a.Action, pattern));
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
