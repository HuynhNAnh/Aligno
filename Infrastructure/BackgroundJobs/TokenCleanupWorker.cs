using Aligno.Domain.Enums;
using Aligno.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.BackgroundJobs;

public class TokenCleanupWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<TokenCleanupWorker> _logger;

    public TokenCleanupWorker(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<TokenCleanupWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var hours = _configuration.GetValue("BackgroundJobs:TokenCleanupIntervalHours", 12);
        using var timer = new PeriodicTimer(TimeSpan.FromHours(Math.Max(1, hours)));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CleanupAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Error in TokenCleanupWorker");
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

    private async Task CleanupAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlignoDbContext>();

        var now = DateTime.UtcNow;
        var purgeBefore = now.AddDays(-30);

        await db.WorkspaceInvitations
            .Where(i => i.Status == InvitationStatus.Pending && i.ExpiresAt < now)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.Status, InvitationStatus.Expired), ct);

        await db.RefreshTokens
            .Where(t => t.ExpiresAt < purgeBefore || (t.RevokedAt != null && t.RevokedAt < purgeBefore))
            .ExecuteDeleteAsync(ct);

        await db.UserVerificationTokens
            .Where(t => t.ExpiresAt < purgeBefore || (t.UsedAt != null && t.UsedAt < purgeBefore))
            .ExecuteDeleteAsync(ct);
    }
}
