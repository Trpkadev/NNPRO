using System.Linq.Expressions;

namespace Backend.Services.Collaborators.Interfaces;

public interface IQuizShuffler {
    IQueryable<T> OrderQuestions<T>(IQueryable<T> query, Expression<Func<T, uint>> idSelector, uint shuffleKey);

    IReadOnlyList<T> OrderQuestions<T>(IEnumerable<T> items, Func<T, uint> idSelector, uint shuffleKey);

    IQueryable<T> OrderOptions<T>(IQueryable<T> query, Expression<Func<T, uint>> idSelector, uint shuffleKey, uint questionId);

    IReadOnlyList<T> OrderOptions<T>(IEnumerable<T> items, Func<T, uint> idSelector, uint shuffleKey, uint questionId);
}