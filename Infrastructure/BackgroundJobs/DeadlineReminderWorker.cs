using Aligno.Application.Interfaces;
using Aligno.Domain.Enums;
using Aligno.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.BackgroundJobs;

public class DeadlineReminderWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<DeadlineReminderWorker> _logger;

    public DeadlineReminderWorker(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<DeadlineReminderWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var minutes = _configuration.GetValue("BackgroundJobs:DeadlineReminderIntervalMinutes", 30);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, minutes)));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ScanDeadlinesAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Error in DeadlineReminderWorker");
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

    private async Task ScanDeadlinesAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlignoDbContext>();
        var dispatcher = scope.ServiceProvider.GetRequiredService<INotificationDispatcher>();

        var now = DateTime.UtcNow;
        var soonCutoff = now.AddHours(24);
        var dedupSince = now.AddHours(-24);

        var candidateTasks = await db.Tasks.AsNoTracking()
            .Where(t => t.DueDate != null
                        && t.Status != WorkTaskStatus.Done
                        && t.Status != WorkTaskStatus.Cancelled
                        && t.DueDate <= soonCutoff
                        && t.Project.Status != ProjectStatus.Archived)
            .Select(t => new
            {
                t.Id,
                t.TaskCode,
                t.Title,
                t.DueDate,
                t.AssigneeId,
                t.ProjectId,
                WorkspaceId = t.Project.WorkspaceId
            })
            .ToListAsync(ct);

        foreach (var task in candidateTasks)
        {
            var isOverdue = task.DueDate < now;
            var tag = isOverdue ? "Quá hạn" : "Sắp đến hạn";
            var title = $"{tag}: {task.TaskCode}";

            var recipients = new HashSet<Guid>();
            if (task.AssigneeId.HasValue)
            {
                recipients.Add(task.AssigneeId.Value);
            }

            if (isOverdue)
            {
                var pms = await db.ProjectMembers.AsNoTracking()
                    .Where(pm => pm.ProjectId == task.ProjectId && pm.Role == ProjectRole.ProjectManager)
                    .Select(pm => pm.UserId)
                    .ToListAsync(ct);
                foreach (var pm in pms) recipients.Add(pm);
            }

            foreach (var recipientId in recipients)
            {
                var alreadyNotified = await db.Notifications.AsNoTracking()
                    .AnyAsync(n => n.RecipientId == recipientId
                                   && n.TaskId == task.Id
                                   && n.EventType == NotificationEventType.Deadline
                                   && n.Title == title
                                   && n.CreatedAt >= dedupSince, ct);

                if (alreadyNotified) continue;

                var message = isOverdue
                    ? $"Công việc {task.TaskCode} ({task.Title}) đã quá hạn vào {task.DueDate:yyyy-MM-dd HH:mm} UTC."
                    : $"Công việc {task.TaskCode} ({task.Title}) sắp đến hạn trong vòng 24 giờ ({task.DueDate:yyyy-MM-dd HH:mm} UTC).";

                await dispatcher.NotifyAsync(
                    recipientId,
                    NotificationEventType.Deadline,
                    title,
                    message,
                    $"/projects/{task.ProjectId}/tasks/{task.Id}",
                    task.WorkspaceId,
                    task.ProjectId,
                    task.Id,
                    ct);
            }
        }
    }
}
