using Backend.Configuration;
using Backend.Data;
using Backend.Logging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Backend.Services.Collaborators;

public sealed class ExpiredRefreshTokenCleanupService(IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<ExpiredRefreshTokenCleanupService> logger, IOptions<BackgroundJobsOptions> backgroundJobsOptions) : BackgroundService {
    private readonly TimeSpan _cleanupInterval = TimeSpan.FromSeconds(backgroundJobsOptions.Value.RefreshTokenCleanupIntervalSeconds);

    protected async override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_cleanupInterval, timeProvider);

        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                var cutoffUtc = timeProvider.GetUtcNow().UtcDateTime.AddDays(-1);
                int deletedCount = await db.RefreshTokens.Where(t => t.ExpiresAtUtc < cutoffUtc)
                    .ExecuteDeleteAsync(stoppingToken);

                if (deletedCount > 0)
                    logger.ExpiredRefreshTokenCleanup(deletedCount);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception)
            {
                logger.ExpiredRefreshTokenCleanupFailed();
            }
    }
}