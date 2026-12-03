namespace Backend.Services.Collaborators.Interfaces;

public interface IAttemptConcurrencyGate {
    Task<IAsyncDisposable> EnterAsync(uint userId, uint quizId, CancellationToken ct);
}