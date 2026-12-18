using Aligno.Application.Interfaces;
using Aligno.Domain.Enums;
using Aligno.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.BackgroundJobs;

public class AbandonedTimerGuardWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AbandonedTimerGuardWorker> _logger;

    public AbandonedTimerGuardWorker(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<AbandonedTimerGuardWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var minutes = _configuration.GetValue("BackgroundJobs:AbandonedTimerCheckIntervalMinutes", 30);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(5, minutes)));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await GuardAbandonedTimersAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Error in AbandonedTimerGuardWorker");
            }

            try
            {
                await timer.WaitForNextTickAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task GuardAbandonedTimersAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlignoDbContext>();
        var realtime = scope.ServiceProvider.GetRequiredService<IRealtimeNotifier>();
        var dispatcher = scope.ServiceProvider.GetRequiredService<INotificationDispatcher>();

        var maxHours = _configuration.GetValue("BackgroundJobs:AbandonedTimerMaxHours", 12);
        var now = DateTime.UtcNow;
        var maxSeconds = maxHours * 3600;

        var runningTimers = await db.ActiveTimers
            .Include(t => t.Task)
            .ThenInclude(task => task.Project)
            .Where(t => !t.IsPaused)
            .ToListAsync(ct);

        foreach (var activeTimer in runningTimers)
        {
            var elapsed = (int)Math.Max(0, (now - activeTimer.StartedAt).TotalSeconds);
            var totalSeconds = activeTimer.AccumulatedSeconds + elapsed;

            if (totalSeconds <= maxSeconds) continue;

            activeTimer.AccumulatedSeconds = totalSeconds;
            activeTimer.IsPaused = true;
            activeTimer.PausedAt = now;
            activeTimer.AutoPausedBySystem = true;
            await db.SaveChangesAsync(ct);

            await realtime.SendToUserAsync(activeTimer.UserId, "TimerStateSynced", new
            {
                state = "Paused",
                activeTimer = new
                {
                    activeTimer.Id,
                    activeTimer.TaskId,
                    taskCode = activeTimer.Task.TaskCode,
                    taskTitle = activeTimer.Task.Title,
                    activeTimer.StartedAt,
                    activeTimer.AccumulatedSeconds,
                    activeTimer.IsPaused,
                    activeTimer.PausedAt,
                    activeTimer.Note,
                    activeTimer.AutoPausedBySystem
                }
            }, ct);

            await dispatcher.NotifyAsync(
                activeTimer.UserId,
                NotificationEventType.Deadline,
                $"Work Timer tự động tạm dừng: {activeTimer.Task.TaskCode}",
                $"Bộ đếm giờ của bạn trên {activeTimer.Task.TaskCode} đã chạy vượt quá {maxHours} giờ và được hệ thống tạm dừng. Vui lòng kiểm tra và lưu thời lượng chính xác.",
                $"/projects/{activeTimer.Task.ProjectId}/tasks/{activeTimer.TaskId}",
                activeTimer.Task.Project.WorkspaceId,
                activeTimer.Task.ProjectId,
                activeTimer.TaskId,
                ct);
        }
    }
}
