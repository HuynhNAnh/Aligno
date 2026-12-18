using System.Security.Claims;
using Aligno.Application.Common;
using Aligno.Application.Interfaces;
using Aligno.Domain.Enums;
using Aligno.Domain.Exceptions;

namespace Aligno.Infrastructure.Security;

public class CurrentUserService : ICurrentUserService
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentUserService(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public Guid? UserId
    {
        get
        {
            var user = _httpContextAccessor.HttpContext?.User;
            var raw = user?.FindFirstValue(ClaimTypes.NameIdentifier) ?? user?.FindFirstValue("sub");
            return Guid.TryParse(raw, out var id) ? id : null;
        }
    }

    public Guid RequiredUserId => UserId ?? throw new UnauthorizedAppException("Yêu cầu đăng nhập.", ErrorCodes.Unauthorized);

    public string? Email => _httpContextAccessor.HttpContext?.User?.FindFirstValue(ClaimTypes.Email)
                            ?? _httpContextAccessor.HttpContext?.User?.FindFirstValue("email");

    public SystemRole SystemRole
    {
        get
        {
            var roleClaim = _httpContextAccessor.HttpContext?.User?.FindFirstValue("sys_role");
            return Enum.TryParse<SystemRole>(roleClaim, true, out var role) ? role : SystemRole.User;
        }
    }

    public bool IsAuthenticated => _httpContextAccessor.HttpContext?.User?.Identity?.IsAuthenticated == true;

    public string? IpAddress => _httpContextAccessor.HttpContext?.Connection?.RemoteIpAddress?.ToString();

    public string? UserAgent => _httpContextAccessor.HttpContext?.Request?.Headers.UserAgent.ToString();
}
