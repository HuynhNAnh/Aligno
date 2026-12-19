using System.Security.Claims;
using Aligno.Application.Common;
using Aligno.Domain.Enums;
using Aligno.Domain.Exceptions;
using Aligno.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Aligno.Presentation.Middlewares;

public class ActiveUserCheckMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IMemoryCache _cache;

    public ActiveUserCheckMiddleware(RequestDelegate next, IMemoryCache cache)
    {
        _next = next;
        _cache = cache;
    }

    public async Task InvokeAsync(HttpContext context, AlignoDbContext db)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var sub = context.User.FindFirstValue(ClaimTypes.NameIdentifier)
                      ?? context.User.FindFirstValue("sub");

            if (Guid.TryParse(sub, out var userId))
            {
                var cacheKey = $"user_status:{userId}";
                if (!_cache.TryGetValue(cacheKey, out UserStatus? status))
                {
                    status = await db.Users.AsNoTracking()
                        .Where(u => u.Id == userId)
                        .Select(u => (UserStatus?)u.Status)
                        .FirstOrDefaultAsync(context.RequestAborted);

                    _cache.Set(cacheKey, status, TimeSpan.FromSeconds(60));
                }

                if (status is null)
                {
                    throw new UnauthorizedAppException("Tài khoản không tồn tại.", ErrorCodes.Unauthorized);
                }

                if (status == UserStatus.Suspended)
                {
                    throw new ForbiddenException(
                        "Tài khoản của bạn đã bị quản trị viên khóa tạm thời.",
                        ErrorCodes.AccountSuspended);
                }

                if (status != UserStatus.Active)
                {
                    throw new ForbiddenException(
                        "Tài khoản chưa được kích hoạt email.",
                        ErrorCodes.EmailNotVerified);
                }
            }
        }

        await _next(context);
    }
}
