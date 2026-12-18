using Aligno.Domain.Enums;

namespace Aligno.Application.DTOs.Auth;

public record RegisterRequest(string FullName, string Email, string Password, string? JobTitle = null, string? TimeZone = null);
public record VerifyEmailRequest(string Token);
public record ResendVerificationRequest(string Email);
public record LoginRequest(string Email, string Password, string? DeviceInfo = null);
public record RefreshTokenRequest(string RefreshToken, string? DeviceInfo = null);
public record LogoutRequest(string? RefreshToken = null);
public record ForgotPasswordRequest(string Email);
public record ResetPasswordRequest(string Token, string NewPassword);
public record UpdateProfileRequest(string FullName, string? JobTitle, string TimeZone);
public record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public record UserSummaryDto(
    Guid Id,
    string Email,
    string FullName,
    string? AvatarUrl,
    string? JobTitle,
    string TimeZone,
    SystemRole SystemRole,
    UserStatus Status);

public record WorkspaceMembershipSummaryDto(
    Guid WorkspaceId,
    string WorkspaceName,
    string Slug,
    string? LogoUrl,
    WorkspaceRole Role);

public record UserProfileDto(
    Guid Id,
    string Email,
    string FullName,
    string? AvatarUrl,
    string? JobTitle,
    string TimeZone,
    SystemRole SystemRole,
    UserStatus Status,
    DateTime? EmailVerifiedAt,
    DateTime? LastLoginAt,
    DateTime CreatedAt,
    List<WorkspaceMembershipSummaryDto> Workspaces);

public record AuthResponseDto(
    string AccessToken,
    DateTime AccessTokenExpiresAt,
    string RefreshToken,
    DateTime RefreshTokenExpiresAt,
    UserSummaryDto User);

public record RegisterResponseDto(
    Guid UserId,
    string Email,
    UserStatus Status,
    string Message,
    string? DebugVerificationToken = null);

public record ForgotPasswordResponseDto(
    string Message,
    string? DebugResetToken = null);
