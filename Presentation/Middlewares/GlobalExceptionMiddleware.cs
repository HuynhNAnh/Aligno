using System.Text.Json;
using Aligno.Application.Common;
using Aligno.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Aligno.Presentation.Middlewares;

public class GlobalExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (DomainException ex)
        {
            _logger.LogWarning(ex, "Domain exception [{ErrorCode}]: {Message}", ex.ErrorCode, ex.Message);
            await WriteProblemAsync(context, ex.StatusCode, ex.ErrorCode, ex.Title, ex.Message, ex.Details);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            _logger.LogWarning(ex, "Optimistic concurrency conflict detected");
            await WriteProblemAsync(
                context,
                StatusCodes.Status409Conflict,
                ErrorCodes.ConcurrencyConflict,
                "Concurrency conflict",
                "Dữ liệu đã bị người dùng khác cập nhật trước đó. Vui lòng tải lại dữ liệu mới nhất.");
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Database update error");
            var pg = ex.InnerException as PostgresException;
            var constraint = pg?.ConstraintName ?? string.Empty;
            var inner = $"{constraint} {ex.InnerException?.Message ?? ex.Message}";

            if (inner.Contains("UX_Sprints_OneActivePerProject", StringComparison.OrdinalIgnoreCase))
            {
                await WriteProblemAsync(context, 409, ErrorCodes.ActiveSprintExists, "Active sprint exists",
                    "Dự án đã có 01 Sprint đang hoạt động (Active). Vui lòng hoàn tất Sprint hiện tại trước.");
                return;
            }
            if (inner.Contains("UX_ActiveTimers_UserId", StringComparison.OrdinalIgnoreCase))
            {
                await WriteProblemAsync(context, 409, ErrorCodes.TimerAlreadyRunning, "Timer already running",
                    "Bạn đang có 01 bộ đếm giờ đang chạy trên công việc khác.");
                return;
            }
            if (inner.Contains("CK_TaskReviews_RejectNoteRequired", StringComparison.OrdinalIgnoreCase))
            {
                await WriteProblemAsync(context, 400, ErrorCodes.RejectReasonRequired, "Reject reason required",
                    "Bắt buộc nhập lý do từ chối khi không phê duyệt công việc.");
                return;
            }
            if (pg?.SqlState == PostgresErrorCodes.UniqueViolation ||
                inner.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase) ||
                inner.Contains("duplicate key", StringComparison.OrdinalIgnoreCase))
            {
                await WriteProblemAsync(context, 409, ErrorCodes.Conflict, "Duplicate resource",
                    "Dữ liệu đã tồn tại trong hệ thống.");
                return;
            }

            await WriteProblemAsync(context, 500, ErrorCodes.InternalError, "Database error",
                "Không thể lưu thay đổi vào cơ sở dữ liệu.");
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // Client disconnected or aborted the request (e.g., rapid navigation); ignore cleanly
        }
        catch (Exception ex) when (IsTransientDatabaseException(ex))
        {
            _logger.LogWarning(ex, "PostgreSQL transient connection/timeout error");
            await WriteProblemAsync(
                context,
                StatusCodes.Status503ServiceUnavailable,
                ErrorCodes.InternalError,
                "Database temporarily unavailable",
                "Kết nối cơ sở dữ liệu tạm thời bị gián đoạn. Vui lòng thử lại sau vài giây.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception");
            await WriteProblemAsync(
                context,
                StatusCodes.Status500InternalServerError,
                ErrorCodes.InternalError,
                "Internal server error",
                "Đã xảy ra lỗi không mong muốn trên hệ thống.");
        }
    }

    private static bool IsTransientDatabaseException(Exception? ex)
    {
        while (ex is not null)
        {
            if (ex is NpgsqlException or TimeoutException) return true;
            ex = ex.InnerException;
        }
        return false;
    }

    private static async Task WriteProblemAsync(
        HttpContext context,
        int statusCode,
        string errorCode,
        string title,
        string detail,
        object? details = null)
    {
        if (context.Response.HasStarted) return;

        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/problem+json; charset=utf-8";

        var payload = new Dictionary<string, object?>
        {
            ["type"] = $"https://aligno.app/errors/{errorCode.ToLowerInvariant().Replace('_', '-')}",
            ["title"] = title,
            ["status"] = statusCode,
            ["errorCode"] = errorCode,
            ["detail"] = detail,
            ["traceId"] = context.TraceIdentifier
        };

        if (details is not null)
        {
            payload["details"] = details;
        }

        await context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions));
    }
}
