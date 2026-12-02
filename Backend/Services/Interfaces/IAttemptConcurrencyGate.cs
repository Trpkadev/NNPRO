namespace Backend.Services.Interfaces;

public interface IAttemptConcurrencyGate {
    Task<IAsyncDisposable> EnterAsync(uint userId, uint quizId, CancellationToken ct);
}
