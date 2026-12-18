using Aligno.Application.Common;
using Aligno.Application.DTOs.Auth;
using Aligno.Application.Interfaces;
using Aligno.Domain.Exceptions;
using Aligno.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.Services;

public class UserService
{
    private readonly AlignoDbContext _db;
    private readonly IFileStorageService _storage;

    public UserService(AlignoDbContext db, IFileStorageService storage)
    {
        _db = db;
        _storage = storage;
    }

    public async Task<UserProfileDto> GetProfileAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException("Không tìm thấy người dùng.");

        var workspaces = await _db.WorkspaceMembers.AsNoTracking()
            .Where(wm => wm.UserId == userId && wm.IsActive && !wm.Workspace.IsDeleted)
            .OrderBy(wm => wm.Workspace.Name)
            .Select(wm => new WorkspaceMembershipSummaryDto(
                wm.WorkspaceId,
                wm.Workspace.Name,
                wm.Workspace.Slug,
                wm.Workspace.LogoUrl,
                wm.Role))
            .ToListAsync(ct);

        return new UserProfileDto(
            user.Id,
            user.Email,
            user.FullName,
            user.AvatarUrl,
            user.JobTitle,
            user.TimeZone,
            user.SystemRole,
            user.Status,
            user.EmailVerifiedAt,
            user.LastLoginAt,
            user.CreatedAt,
            workspaces);
    }

    public async Task<UserProfileDto> UpdateProfileAsync(Guid userId, UpdateProfileRequest req, CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new NotFoundException("Không tìm thấy người dùng.");

        user.FullName = req.FullName.Trim();
        user.JobTitle = req.JobTitle?.Trim();
        if (!string.IsNullOrWhiteSpace(req.TimeZone))
        {
            user.TimeZone = req.TimeZone.Trim();
        }

        await _db.SaveChangesAsync(ct);
        return await GetProfileAsync(userId, ct);
    }

    public async Task<string> UploadAvatarAsync(Guid userId, IFormFile file, CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new NotFoundException("Không tìm thấy người dùng.");

        var url = await _storage.SaveUserAvatarAsync(userId, file, ct);
        user.AvatarUrl = url;
        await _db.SaveChangesAsync(ct);
        return url;
    }

    public async Task ChangePasswordAsync(Guid userId, ChangePasswordRequest req, CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new NotFoundException("Không tìm thấy người dùng.");

        if (!BCrypt.Net.BCrypt.Verify(req.CurrentPassword, user.PasswordHash))
        {
            throw new ValidationAppException("Mật khẩu hiện tại không đúng.", ErrorCodes.InvalidCredentials);
        }

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.NewPassword);
        await _db.SaveChangesAsync(ct);
    }
}
