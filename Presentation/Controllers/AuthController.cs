using Aligno.Application.Common;
using Aligno.Application.DTOs.Auth;
using Aligno.Application.Interfaces;
using Aligno.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aligno.Presentation.Controllers;

/// <summary>Nhóm 1: Xác thực tài khoản (Đăng ký, Xác thực Email, Đăng nhập, Refresh Token, Đặt lại mật khẩu — UC-01..UC-03)</summary>
[ApiController]
[Route("api/v1/auth")]
public class AuthController : ControllerBase
{
    private readonly AuthService _authService;
    private readonly ICurrentUserService _currentUser;

    public AuthController(AuthService authService, ICurrentUserService currentUser)
    {
        _authService = authService;
        _currentUser = currentUser;
    }

    /// <summary>[UC-01] Đăng ký tài khoản mới và gửi email kích hoạt (ở Dev trả kèm debugVerificationToken)</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<ActionResult<ApiResponse<RegisterResponseDto>>> Register([FromBody] RegisterRequest req, CancellationToken ct)
    {
        var result = await _authService.RegisterAsync(req, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<RegisterResponseDto>.Ok(result));
    }

    /// <summary>[UC-01] Kích hoạt tài khoản bằng mã xác thực từ email</summary>
    [HttpPost("verify-email")]
    [AllowAnonymous]
    public async Task<ActionResult<ApiResponse<object>>> VerifyEmail([FromBody] VerifyEmailRequest req, CancellationToken ct)
    {
        await _authService.VerifyEmailAsync(req, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Xác thực email thành công. Bạn có thể đăng nhập ngay bây giờ." }));
    }

    /// <summary>[UC-01] Gửi lại email xác thực tài khoản</summary>
    [HttpPost("resend-verification")]
    [AllowAnonymous]
    public async Task<ActionResult<ApiResponse<object>>> ResendVerification([FromBody] ResendVerificationRequest req, CancellationToken ct)
    {
        var debugToken = await _authService.ResendVerificationAsync(req, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Nếu tài khoản đang chờ kích hoạt, email xác thực đã được gửi lại.", debugVerificationToken = debugToken }));
    }

    /// <summary>[UC-02] Đăng nhập nhận cặp Access Token + Refresh Token (mật khẩu demo: Aligno@123)</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<ApiResponse<AuthResponseDto>>> Login([FromBody] LoginRequest req, CancellationToken ct)
    {
        var result = await _authService.LoginAsync(req, ct);
        return Ok(ApiResponse<AuthResponseDto>.Ok(result));
    }

    /// <summary>[UC-02] Cấp mới Access Token &amp; xoay vòng Refresh Token (Rotation)</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<ActionResult<ApiResponse<AuthResponseDto>>> Refresh([FromBody] RefreshTokenRequest req, CancellationToken ct)
    {
        var result = await _authService.RefreshAsync(req, ct);
        return Ok(ApiResponse<AuthResponseDto>.Ok(result));
    }

    /// <summary>[UC-02] Đăng xuất và thu hồi Refresh Token hiện tại</summary>
    [HttpPost("logout")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<object>>> Logout([FromBody] LogoutRequest? req, CancellationToken ct)
    {
        await _authService.LogoutAsync(_currentUser.RequiredUserId, req, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đăng xuất thành công." }));
    }

    /// <summary>[UC-03] Yêu cầu gửi mã đặt lại mật khẩu qua email</summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    public async Task<ActionResult<ApiResponse<ForgotPasswordResponseDto>>> ForgotPassword([FromBody] ForgotPasswordRequest req, CancellationToken ct)
    {
        var result = await _authService.ForgotPasswordAsync(req, ct);
        return Ok(ApiResponse<ForgotPasswordResponseDto>.Ok(result));
    }

    /// <summary>[UC-03] Đặt lại mật khẩu mới bằng token và thu hồi các phiên cũ</summary>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    public async Task<ActionResult<ApiResponse<object>>> ResetPassword([FromBody] ResetPasswordRequest req, CancellationToken ct)
    {
        await _authService.ResetPasswordAsync(req, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đặt lại mật khẩu thành công." }));
    }
}
