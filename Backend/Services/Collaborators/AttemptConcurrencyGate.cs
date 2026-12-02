using System.Collections.Concurrent;
using Backend.Services.Collaborators.Interfaces;

namespace Backend.Services.Collaborators;

public sealed class AttemptConcurrencyGate : IAttemptConcurrencyGate {
    private readonly ConcurrentDictionary<(uint UserId, uint QuizId), SemaphoreSlim> _locks = new();

    public async Task<IAsyncDisposable> EnterAsync(uint userId, uint quizId, CancellationToken ct)
    {
        var key = (userId, quizId);
        var semaphore = _locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await semaphore.WaitAsync(ct);
        return new Lease(_locks, key, semaphore);
    }

    private sealed class Lease(ConcurrentDictionary<(uint UserId, uint QuizId), SemaphoreSlim> locks, (uint UserId, uint QuizId) key, SemaphoreSlim semaphore) : IAsyncDisposable {
        private int _released;

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
                semaphore.Release();
            if (semaphore.CurrentCount != 1)
                return ValueTask.CompletedTask;

            if (locks.TryGetValue(key, out var current) && ReferenceEquals(current, semaphore))
                locks.TryRemove(key, out _);
            return ValueTask.CompletedTask;
        }
    }
}