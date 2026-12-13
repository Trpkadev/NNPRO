namespace Backend.Services.Collaborators.Interfaces;

public interface IQuizShuffler {
    IReadOnlyList<T> OrderQuestions<T>(IEnumerable<T> items, Func<T, uint> idSelector, uint shuffleKey);

    IReadOnlyList<T> OrderOptions<T>(IEnumerable<T> items, Func<T, uint> idSelector, uint shuffleKey, uint questionId);
}