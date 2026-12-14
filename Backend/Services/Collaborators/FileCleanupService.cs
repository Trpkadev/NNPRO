using Backend.Configuration;
using Backend.Data;
using Backend.Logging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Backend.Services.Collaborators;

public sealed class FileCleanupService(IDbContextFactory<AppDbContext> dbContextFactory, IOptions<BackgroundJobsOptions> config, IOptions<FileStorageOptions> fileStorageOptions, TimeProvider timeProvider, ILogger<FileCleanupService> logger) : BackgroundService {
    private async Task CleanupDeletedFilesAsync(CancellationToken ct)
    {
        ushort batchSize = fileStorageOptions.Value.FileCleanupBatchSize;
        var cutoffUtc = timeProvider.GetUtcNow().UtcDateTime.AddSeconds(-fileStorageOptions.Value.DeletedFileRetentionSeconds);

        string normalizedRoot = Path.GetFullPath(fileStorageOptions.Value.RootPath);
        string rootPrefix = Path.EndsInDirectorySeparator(normalizedRoot) ? normalizedRoot : normalizedRoot + Path.DirectorySeparatorChar;

        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        long lastId = 0;

        while (true)
        {
            long id = lastId;
            var batch = await db.StoredFiles
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(f => f.DeletedAtUtc != null && f.DeletedAtUtc <= cutoffUtc && f.Id > id)
                .OrderBy(f => f.Id)
                .Select(f => new { f.Id, f.StoragePath })
                .Take(batchSize)
                .ToListAsync(ct);

            if (batch.Count == 0)
                break;

            lastId = batch[^1].Id;
            var deletedIds = new List<long>(batch.Count);

            foreach (var file in batch)
            {
                string fullPath = Path.GetFullPath(Path.Combine(normalizedRoot, file.StoragePath));
                if (!fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    logger.StoredFilePhysicalDeleteSkipped(file.Id, file.StoragePath);
                    continue;
                }

                try
                {
                    if (File.Exists(fullPath))
                        File.Delete(fullPath);

                    deletedIds.Add(file.Id);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    logger.StoredFilePhysicalDeleteFailedDetailed(ex, file.Id, fullPath);
                }
            }

            if (deletedIds.Count > 0)
                await db.StoredFiles
                    .IgnoreQueryFilters()
                    .Where(f => deletedIds.Contains(f.Id))
                    .ExecuteDeleteAsync(ct);

            if (batch.Count < batchSize)
                break;
        }
    }

    protected async override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer timer = new(TimeSpan.FromSeconds(config.Value.FileCleanupIntervalSeconds), timeProvider);

        while (await timer.WaitForNextTickAsync(stoppingToken))
            try
            {
                await CleanupDeletedFilesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.StoredFilePhysicalDeleteFailed(ex);
            }
    }
}