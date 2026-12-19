using Aligno.Application.Common;
using Aligno.Application.DTOs.Auth;
using Aligno.Application.Interfaces;
using Aligno.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aligno.Presentation.Controllers;

/// <summary>Nhóm 1: Hồ sơ cá nhân, Ảnh đại diện &amp; Đổi mật khẩu (UC-04, UC-05)</summary>
[ApiController]
[Route("api/v1/users")]
public class UsersController : ControllerBase
{
    private readonly UserService _userService;
    private readonly ICurrentUserService _currentUser;
    private readonly IFileStorageService _storage;

    public UsersController(UserService userService, ICurrentUserService currentUser, IFileStorageService storage)
    {
        _userService = userService;
        _currentUser = currentUser;
        _storage = storage;
    }

    /// <summary>[UC-04] Lấy hồ sơ cá nhân hiện tại và danh sách Workspace đang tham gia</summary>
    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<UserProfileDto>>> GetMe(CancellationToken ct)
    {
        var result = await _userService.GetProfileAsync(_currentUser.RequiredUserId, ct);
        return Ok(ApiResponse<UserProfileDto>.Ok(result));
    }

    /// <summary>[UC-04] Cập nhật họ tên, chức danh và múi giờ hiển thị</summary>
    [HttpPut("me")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<UserProfileDto>>> UpdateMe([FromBody] UpdateProfileRequest req, CancellationToken ct)
    {
        var result = await _userService.UpdateProfileAsync(_currentUser.RequiredUserId, req, ct);
        return Ok(ApiResponse<UserProfileDto>.Ok(result));
    }

    /// <summary>[UC-04] Tải lên ảnh đại diện (PNG/JPG/GIF/WEBP, tối đa 5MB)</summary>
    [HttpPost("me/avatar")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<object>>> UploadAvatar(IFormFile file, CancellationToken ct)
    {
        var avatarUrl = await _userService.UploadAvatarAsync(_currentUser.RequiredUserId, file, ct);
        return Ok(ApiResponse<object>.Ok(new { avatarUrl }));
    }

    [HttpGet("{userId:guid}/avatar/{fileName}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetAvatar(Guid userId, string fileName, CancellationToken ct)
    {
        var safeFile = Path.GetFileName(fileName);
        var relPath = $"avatars/{userId:N}/{safeFile}";
        var ext = Path.GetExtension(safeFile).ToLowerInvariant();
        var contentType = ext switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            _ => "application/octet-stream"
        };
        var (stream, ctType) = await _storage.OpenReadAsync(relPath, contentType, ct);
        return File(stream, ctType);
    }

    /// <summary>[UC-05] Đổi mật khẩu hiện tại</summary>
    [HttpPut("me/password")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<object>>> ChangePassword([FromBody] ChangePasswordRequest req, CancellationToken ct)
    {
        await _userService.ChangePasswordAsync(_currentUser.RequiredUserId, req, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đổi mật khẩu thành công." }));
    }
}
