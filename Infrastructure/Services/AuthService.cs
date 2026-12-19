using System.Text.Json;
using Aligno.Application.Common;
using Aligno.Application.DTOs.Auth;
using Aligno.Application.Interfaces;
using Aligno.Domain.Entities;
using Aligno.Domain.Enums;
using Aligno.Domain.Exceptions;
using Aligno.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.Services;

public class AuthService
{
    private readonly AlignoDbContext _db;
    private readonly IJwtTokenService _jwt;
    private readonly IEmailService _email;
    private readonly ICurrentUserService _currentUser;
    private readonly IWebHostEnvironment _env;
    private readonly IConfiguration _config;

    public AuthService(
        AlignoDbContext db,
        IJwtTokenService jwt,
        IEmailService email,
        ICurrentUserService currentUser,
        IWebHostEnvironment env,
        IConfiguration config)
    {
        _db = db;
        _jwt = jwt;
        _email = email;
        _currentUser = currentUser;
        _env = env;
        _config = config;
    }

    public async Task<RegisterResponseDto> RegisterAsync(RegisterRequest req, CancellationToken ct = default)
    {
        var normalizedEmail = req.Email.Trim().ToLowerInvariant();
        if (await _db.Users.AnyAsync(u => u.Email == normalizedEmail, ct))
        {
            throw new ConflictException("Email này đã được đăng ký trong hệ thống.", ErrorCodes.Conflict);
        }

        var now = DateTime.UtcNow;
        var user = new User
        {
            Email = normalizedEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password),
            FullName = req.FullName.Trim(),
            JobTitle = req.JobTitle?.Trim(),
            TimeZone = string.IsNullOrWhiteSpace(req.TimeZone) ? "Asia/Ho_Chi_Minh" : req.TimeZone.Trim(),
            SystemRole = SystemRole.User,
            Status = UserStatus.PendingVerification,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.Users.Add(user);

        foreach (var eventType in Enum.GetValues<NotificationEventType>())
        {
            _db.NotificationPreferences.Add(new NotificationPreference
            {
                User = user,
                EventType = eventType,
                EnableInApp = true,
                EnableEmail = true
            });
        }

        var rawToken = _jwt.GenerateSecureRandomToken(32);
        var tokenEntity = new UserVerificationToken
        {
            User = user,
            TokenHash = _jwt.HashToken(rawToken),
            TokenType = VerificationTokenType.EmailVerification,
            ExpiresAt = now.AddHours(24),
            CreatedAt = now
        };
        _db.UserVerificationTokens.Add(tokenEntity);

        await _db.SaveChangesAsync(ct);

        var baseUrl = _config["Email:FrontendBaseUrl"] ?? "http://localhost:5039";
        await _email.SendAsync(
            user.Email,
            "[Aligno] Xác thực tài khoản của bạn",
            $"<p>Chào {System.Net.WebUtility.HtmlEncode(user.FullName)},</p><p>Vui lòng kích hoạt tài khoản tại: <a href='{baseUrl}/app/?verify={rawToken}'>Xác thực Email</a> (Token: <code>{rawToken}</code>)</p>",
            ct);

        return new RegisterResponseDto(
            user.Id,
            user.Email,
            user.Status,
            "Đăng ký thành công. Vui lòng kiểm tra email để kích hoạt tài khoản.",
            ShouldExposeInlineToken() ? rawToken : null);
    }

    public async Task VerifyEmailAsync(VerifyEmailRequest req, CancellationToken ct = default)
    {
        var hash = _jwt.HashToken(req.Token.Trim());
        var token = await _db.UserVerificationTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == hash && t.TokenType == VerificationTokenType.EmailVerification, ct);

        if (token is null || token.UsedAt.HasValue || token.ExpiresAt < DateTime.UtcNow)
        {
            throw new ValidationAppException("Liên kết hoặc mã xác thực không hợp lệ hoặc đã hết hạn.", ErrorCodes.TokenInvalid);
        }

        var now = DateTime.UtcNow;
        token.UsedAt = now;
        token.User.Status = UserStatus.Active;
        token.User.EmailVerifiedAt = now;
        token.User.UpdatedAt = now;

        await _db.SaveChangesAsync(ct);
    }

    public async Task<string?> ResendVerificationAsync(ResendVerificationRequest req, CancellationToken ct = default)
    {
        var normalizedEmail = req.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);
        if (user is null || user.Status != UserStatus.PendingVerification)
        {
            return null;
        }

        var now = DateTime.UtcNow;
        var rawToken = _jwt.GenerateSecureRandomToken(32);
        _db.UserVerificationTokens.Add(new UserVerificationToken
        {
            UserId = user.Id,
            TokenHash = _jwt.HashToken(rawToken),
            TokenType = VerificationTokenType.EmailVerification,
            ExpiresAt = now.AddHours(24),
            CreatedAt = now
        });

        await _db.SaveChangesAsync(ct);

        var baseUrl = _config["Email:FrontendBaseUrl"] ?? "http://localhost:5039";
        await _email.SendAsync(
            user.Email,
            "[Aligno] Gửi lại liên kết xác thực Email",
            $"<p>Liên kết kích hoạt mới: <a href='{baseUrl}/app/?verify={rawToken}'>Xác thực Email</a> (Token: <code>{rawToken}</code>)</p>",
            ct);

        return ShouldExposeInlineToken() ? rawToken : null;
    }

    public async Task<AuthResponseDto> LoginAsync(LoginRequest req, CancellationToken ct = default)
    {
        var normalizedEmail = req.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);

        if (user is null || !BCrypt.Net.BCrypt.Verify(req.Password, user.PasswordHash))
        {
            _db.SystemAuditLogs.Add(new SystemAuditLog
            {
                ActorId = user?.Id,
                Action = "LOGIN_FAILED",
                TargetEntity = "User",
                TargetEntityId = user?.Id.ToString(),
                IpAddress = _currentUser.IpAddress,
                UserAgent = _currentUser.UserAgent,
                MetadataJson = JsonSerializer.Serialize(new { email = normalizedEmail })
            });
            await _db.SaveChangesAsync(ct);
            throw new UnauthorizedAppException("Email hoặc mật khẩu không chính xác.", ErrorCodes.InvalidCredentials);
        }

        if (user.Status == UserStatus.PendingVerification)
        {
            throw new ForbiddenException("Tài khoản chưa được kích hoạt email.", ErrorCodes.EmailNotVerified);
        }

        if (user.Status == UserStatus.Suspended)
        {
            throw new ForbiddenException("Tài khoản của bạn đã bị quản trị viên khóa.", ErrorCodes.AccountSuspended);
        }

        var tokens = _jwt.GenerateTokens(user);
        user.LastLoginAt = DateTime.UtcNow;

        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = _jwt.HashToken(tokens.RefreshToken),
            ExpiresAt = tokens.RefreshTokenExpiresAt,
            DeviceInfo = req.DeviceInfo ?? _currentUser.UserAgent,
            CreatedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);

        return new AuthResponseDto(
            tokens.AccessToken,
            tokens.AccessTokenExpiresAt,
            tokens.RefreshToken,
            tokens.RefreshTokenExpiresAt,
            MapUserSummary(user));
    }

    public async Task<AuthResponseDto> RefreshAsync(RefreshTokenRequest req, CancellationToken ct = default)
    {
        var hash = _jwt.HashToken(req.RefreshToken.Trim());
        var existing = await _db.RefreshTokens
            .Include(rt => rt.User)
            .FirstOrDefaultAsync(rt => rt.TokenHash == hash, ct);

        if (existing is null || existing.RevokedAt.HasValue || existing.ExpiresAt <= DateTime.UtcNow)
        {
            throw new UnauthorizedAppException("Refresh Token không hợp lệ hoặc đã hết hạn.", ErrorCodes.TokenInvalid);
        }

        if (existing.User.Status == UserStatus.Suspended)
        {
            throw new ForbiddenException("Tài khoản đã bị khóa.", ErrorCodes.AccountSuspended);
        }

        var now = DateTime.UtcNow;
        existing.RevokedAt = now;

        var tokens = _jwt.GenerateTokens(existing.User);
        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = existing.UserId,
            TokenHash = _jwt.HashToken(tokens.RefreshToken),
            ExpiresAt = tokens.RefreshTokenExpiresAt,
            DeviceInfo = req.DeviceInfo ?? existing.DeviceInfo,
            CreatedAt = now
        });

        await _db.SaveChangesAsync(ct);

        return new AuthResponseDto(
            tokens.AccessToken,
            tokens.AccessTokenExpiresAt,
            tokens.RefreshToken,
            tokens.RefreshTokenExpiresAt,
            MapUserSummary(existing.User));
    }

    public async Task LogoutAsync(Guid userId, LogoutRequest? req, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(req?.RefreshToken))
        {
            var hash = _jwt.HashToken(req.RefreshToken.Trim());
            await _db.RefreshTokens
                .Where(rt => rt.UserId == userId && rt.TokenHash == hash && rt.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(rt => rt.RevokedAt, now), ct);
        }
        else
        {
            await _db.RefreshTokens
                .Where(rt => rt.UserId == userId && rt.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(rt => rt.RevokedAt, now), ct);
        }
    }

    public async Task<ForgotPasswordResponseDto> ForgotPasswordAsync(ForgotPasswordRequest req, CancellationToken ct = default)
    {
        var normalizedEmail = req.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail && u.Status != UserStatus.Suspended, ct);
        string? debugToken = null;

        if (user is not null)
        {
            var rawToken = _jwt.GenerateSecureRandomToken(32);
            _db.UserVerificationTokens.Add(new UserVerificationToken
            {
                UserId = user.Id,
                TokenHash = _jwt.HashToken(rawToken),
                TokenType = VerificationTokenType.PasswordReset,
                ExpiresAt = DateTime.UtcNow.AddHours(2),
                CreatedAt = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(ct);

            var baseUrl = _config["Email:FrontendBaseUrl"] ?? "http://localhost:5039";
            await _email.SendAsync(
                user.Email,
                "[Aligno] Đặt lại mật khẩu",
                $"<p>Liên kết đặt lại mật khẩu (hiệu lực 2 giờ): <a href='{baseUrl}/app/?reset={rawToken}'>Đặt lại mật khẩu</a> (Token: <code>{rawToken}</code>)</p>",
                ct);

            if (ShouldExposeInlineToken()) debugToken = rawToken;
        }

        return new ForgotPasswordResponseDto(
            "Nếu email tồn tại trong hệ thống, hướng dẫn đặt lại mật khẩu đã được gửi.",
            debugToken);
    }

    public async Task ResetPasswordAsync(ResetPasswordRequest req, CancellationToken ct = default)
    {
        var hash = _jwt.HashToken(req.Token.Trim());
        var token = await _db.UserVerificationTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == hash && t.TokenType == VerificationTokenType.PasswordReset, ct);

        if (token is null || token.UsedAt.HasValue || token.ExpiresAt < DateTime.UtcNow)
        {
            throw new ValidationAppException("Mã đặt lại mật khẩu không hợp lệ hoặc đã hết hạn.", ErrorCodes.TokenInvalid);
        }

        var now = DateTime.UtcNow;
        token.UsedAt = now;
        token.User.PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.NewPassword);
        token.User.UpdatedAt = now;

        await _db.RefreshTokens
            .Where(rt => rt.UserId == token.UserId && rt.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(rt => rt.RevokedAt, now), ct);

        await _db.SaveChangesAsync(ct);
    }

    public static UserSummaryDto MapUserSummary(User u) =>
        new(u.Id, u.Email, u.FullName, u.AvatarUrl, u.JobTitle, u.TimeZone, u.SystemRole, u.Status);

    private bool ShouldExposeInlineToken() =>
        _env.IsDevelopment() ||
        (string.IsNullOrWhiteSpace(_config["Email:SmtpHost"]) && _config.GetValue("Email:ExposeInlineTokensWhenNoSmtp", true));
}
