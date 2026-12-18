using Aligno.Application.Interfaces;
using Aligno.Domain.Entities;
using Aligno.Domain.Enums;
using Aligno.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.BackgroundJobs;

public class SprintDailySnapshotWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<SprintDailySnapshotWorker> _logger;

    public SprintDailySnapshotWorker(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<SprintDailySnapshotWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var minutes = _configuration.GetValue("BackgroundJobs:SprintSnapshotCheckIntervalMinutes", 60);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(5, minutes)));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CaptureActiveSprintSnapshotsAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Error in SprintDailySnapshotWorker");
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

    private async Task CaptureActiveSprintSnapshotsAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlignoDbContext>();
        var dispatcher = scope.ServiceProvider.GetRequiredService<INotificationDispatcher>();

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var activeSprints = await db.Sprints
            .Include(s => s.Project)
            .Where(s => s.Status == SprintStatus.Active && s.Project.Status != ProjectStatus.Archived)
            .ToListAsync(ct);

        foreach (var sprint in activeSprints)
        {
            var tasks = await db.Tasks.AsNoTracking()
                .Where(t => t.SprintId == sprint.Id && t.Status != WorkTaskStatus.Cancelled)
                .ToListAsync(ct);

            var doneTasks = tasks.Where(t => t.Status == WorkTaskStatus.Done).ToList();
            var remainingTasks = tasks.Where(t => t.Status != WorkTaskStatus.Done).ToList();

            var snapshot = await db.SprintDailySnapshots
                .FirstOrDefaultAsync(s => s.SprintId == sprint.Id && s.SnapshotDate == today, ct);

            if (snapshot is null)
            {
                snapshot = new SprintDailySnapshot
                {
                    SprintId = sprint.Id,
                    SnapshotDate = today
                };
                db.SprintDailySnapshots.Add(snapshot);
            }

            snapshot.RemainingPoints = remainingTasks.Sum(t => t.StoryPoints ?? 0m);
            snapshot.CompletedPoints = doneTasks.Sum(t => t.StoryPoints ?? 0m);
            snapshot.RemainingTasks = remainingTasks.Count;
            snapshot.CompletedTasks = doneTasks.Count;
            snapshot.RemainingEstimateHours = remainingTasks.Sum(t => t.EstimateHours ?? 0m);

            await db.SaveChangesAsync(ct);

            // Notify PMs if Sprint ends within 24 hours
            var daysLeft = sprint.EndDate.DayNumber - today.DayNumber;
            if (daysLeft <= 1 && daysLeft >= 0)
            {
                var pms = await db.ProjectMembers.AsNoTracking()
                    .Where(pm => pm.ProjectId == sprint.ProjectId && pm.Role == ProjectRole.ProjectManager)
                    .Select(pm => pm.UserId)
                    .ToListAsync(ct);

                var title = $"Sprint sắp kết thúc: {sprint.Name}";
                var dedupSince = DateTime.UtcNow.AddHours(-24);

                foreach (var pmId in pms)
                {
                    var sent = await db.Notifications.AsNoTracking().AnyAsync(n =>
                        n.RecipientId == pmId && n.ProjectId == sprint.ProjectId &&
                        n.EventType == NotificationEventType.Sprint && n.Title == title && n.CreatedAt >= dedupSince, ct);

                    if (!sent)
                    {
                        await dispatcher.NotifyAsync(
                            pmId,
                            NotificationEventType.Sprint,
                            title,
                            $"Sprint '{sprint.Name}' dự kiến kết thúc vào {sprint.EndDate:yyyy-MM-dd}. Còn {remainingTasks.Count} công việc chưa hoàn thành.",
                            $"/projects/{sprint.ProjectId}/backlog",
                            sprint.Project.WorkspaceId,
                            sprint.ProjectId,
                            null,
                            ct);
                    }
                }
            }
        }
    }
}
