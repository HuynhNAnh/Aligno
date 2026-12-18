using Aligno.Application.Common;
using Aligno.Application.DTOs.Auth;
using Aligno.Application.Interfaces;
using Aligno.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aligno.Controllers;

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

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<UserProfileDto>>> GetMe(CancellationToken ct)
    {
        var result = await _userService.GetProfileAsync(_currentUser.RequiredUserId, ct);
        return Ok(ApiResponse<UserProfileDto>.Ok(result));
    }

    [HttpPut("me")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<UserProfileDto>>> UpdateMe([FromBody] UpdateProfileRequest req, CancellationToken ct)
    {
        var result = await _userService.UpdateProfileAsync(_currentUser.RequiredUserId, req, ct);
        return Ok(ApiResponse<UserProfileDto>.Ok(result));
    }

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

    [HttpPut("me/password")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<object>>> ChangePassword([FromBody] ChangePasswordRequest req, CancellationToken ct)
    {
        await _userService.ChangePasswordAsync(_currentUser.RequiredUserId, req, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đổi mật khẩu thành công." }));
    }
}
