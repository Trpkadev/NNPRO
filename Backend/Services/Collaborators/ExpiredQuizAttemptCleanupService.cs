using Backend.Configuration;
using Backend.Data;
using Backend.Logging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Backend.Services.Collaborators;

public sealed class ExpiredQuizAttemptCleanupService(IDbContextFactory<AppDbContext> dbContextFactory, IOptions<BackgroundJobsOptions> config, TimeProvider timeProvider, ILogger<ExpiredQuizAttemptCleanupService> logger) : BackgroundService {
    protected async override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer timer = new(TimeSpan.FromSeconds(config.Value.QuizAttemptCleanupIntervalSeconds), timeProvider);

        while (await timer.WaitForNextTickAsync(stoppingToken))
            try
            {
                int expiredCount = await CloseExpiredAttemptsAsync(stoppingToken);
                if (expiredCount > 0)
                    logger.ExpiredAttemptsSwept(expiredCount);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Failed to close expired quiz attempts");
            }
    }

    private async Task<int> CloseExpiredAttemptsAsync(CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        int closedCount = 0;

        await using var db = await dbContextFactory.CreateDbContextAsync(ct);

        while (true)
        {
            uint[] expiredIds = await db.QuizAttempts.AsNoTracking()
                .Where(attempt => attempt.SubmittedAtUtc == null)
                .Where(QuizAttemptPolicy.ExpiredAt(nowUtc, config.Value.NetworkDelayToleranceSeconds))
                .OrderBy(attempt => attempt.QuizId)
                .ThenBy(attempt => attempt.Id)
                .Select(attempt => attempt.Id)
                .Take(config.Value.QuizAttemptCleanupBatchSize)
                .ToArrayAsync(ct);

            if (expiredIds.Length == 0)
                break;

            closedCount += await db.QuizAttempts
                .Where(attempt => expiredIds.Contains(attempt.Id) && attempt.SubmittedAtUtc == null)
                .ExecuteUpdateAsync(setters => setters
                        .SetProperty(attempt => attempt.SubmittedAtUtc, nowUtc)
                        .SetProperty(attempt => attempt.ScorePercent, 0m)
                        .SetProperty(attempt => attempt.IsPassed, false),
                    ct);
        }

        return closedCount;
    }
}