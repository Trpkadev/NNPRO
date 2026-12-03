using System.Data;
using Backend.Data;
using Backend.Services.Collaborators.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services.Collaborators;

public sealed class AttemptConcurrencyGate(IDbContextFactory<AppDbContext> dbContextFactory) : IAttemptConcurrencyGate {
    private static readonly TimeSpan LockAcquireTimeout = TimeSpan.FromSeconds(15);
    private readonly Dictionary<(uint UserId, uint QuizId), Entry> _locks = new();

    private readonly Lock _sync = new();

    public async Task<IAsyncDisposable> EnterAsync(uint userId, uint quizId, CancellationToken ct)
    {
        var key = (userId, quizId);
        Entry entry;

        lock (_sync)
        {
            if (!_locks.TryGetValue(key, out entry!))
            {
                entry = new Entry();
                _locks[key] = entry;
            }

            entry.RefCount++;
        }

        try
        {
            await entry.Semaphore.WaitAsync(ct);
        }
        catch
        {
            ReleaseLocalEntry(key, entry, false);
            throw;
        }

        AppDbContext? dbContext = null;
        string lockName = $"Elearning_attempt_{userId}_{quizId}";

        try
        {
            dbContext = await dbContextFactory.CreateDbContextAsync(ct);
            var connection = dbContext.Database.GetDbConnection();
            if (connection.State != ConnectionState.Open)
                await connection.OpenAsync(ct);

            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT GET_LOCK(@lockName, @timeoutSeconds);";

            var nameParam = command.CreateParameter();
            nameParam.ParameterName = "@lockName";
            nameParam.Value = lockName;
            command.Parameters.Add(nameParam);

            var timeoutParam = command.CreateParameter();
            timeoutParam.ParameterName = "@timeoutSeconds";
            timeoutParam.Value = (int)LockAcquireTimeout.TotalSeconds;
            command.Parameters.Add(timeoutParam);

            object? result = await command.ExecuteScalarAsync(ct);
            long acquired = result is null or DBNull ? -1 : Convert.ToInt64(result);

            return acquired != 1
                ? throw new TimeoutException($"Timed out waiting for distributed attempt lock '{lockName}'.")
                : new Lease(this, key, entry, dbContext, lockName);

        }
        catch
        {
            if (dbContext is not null)
                await dbContext.DisposeAsync();

            ReleaseLocalEntry(key, entry, true);
            throw;
        }
    }

    private void ReleaseLocalEntry((uint UserId, uint QuizId) key, Entry entry, bool releaseSemaphore)
    {
        bool shouldDispose = false;

        lock (_sync)
        {
            if (releaseSemaphore)
                entry.Semaphore.Release();

            if (--entry.RefCount == 0)
            {
                _locks.Remove(key);
                shouldDispose = true;
            }
        }

        if (shouldDispose)
            entry.Semaphore.Dispose();
    }

    private sealed class Entry {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);
        public int RefCount { get; set; }
    }

    private sealed class Lease(AttemptConcurrencyGate gate, (uint UserId, uint QuizId) key, Entry entry, AppDbContext dbContext, string lockName) : IAsyncDisposable {
        private int _released;

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0)
                return;

            try
            {
                var connection = dbContext.Database.GetDbConnection();
                if (connection.State == ConnectionState.Open)
                {
                    await using var command = connection.CreateCommand();
                    command.CommandText = "SELECT RELEASE_LOCK(@lockName);";

                    var nameParam = command.CreateParameter();
                    nameParam.ParameterName = "@lockName";
                    nameParam.Value = lockName;
                    command.Parameters.Add(nameParam);

                    await command.ExecuteScalarAsync(CancellationToken.None);
                }
            }
            catch
            {
                // If RELEASE_LOCK fails, DisposeAsync closes connection and MariaDB unlocks the lock on its own.
            }
            finally
            {
                await dbContext.DisposeAsync();
                gate.ReleaseLocalEntry(key, entry, true);
            }
        }
    }
}