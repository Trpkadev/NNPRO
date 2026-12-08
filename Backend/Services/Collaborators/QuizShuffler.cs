using System.Linq.Expressions;
using Backend.Services.Collaborators.Interfaces;

namespace Backend.Services.Collaborators;

public sealed class QuizShuffler : IQuizShuffler {
    public IQueryable<T> OrderQuestions<T>(IQueryable<T> query, Expression<Func<T, uint>> idSelector, uint shuffleKey) => ApplyOrderBy(query, idSelector, GetQuestionSeed(shuffleKey));

    public IReadOnlyList<T> OrderQuestions<T>(IEnumerable<T> items, Func<T, uint> idSelector, uint shuffleKey)
    {
        long seed = GetQuestionSeed(shuffleKey);
        return [.. items.OrderBy(item => GetOrderKey(idSelector(item), seed))];
    }

    public IQueryable<T> OrderOptions<T>(IQueryable<T> query, Expression<Func<T, uint>> idSelector, uint shuffleKey, uint questionId) => ApplyOrderBy(query, idSelector, GetOptionSeed(shuffleKey, questionId));

    public IReadOnlyList<T> OrderOptions<T>(IEnumerable<T> items, Func<T, uint> idSelector, uint shuffleKey, uint questionId)
    {
        long seed = GetOptionSeed(shuffleKey, questionId);
        return [.. items.OrderBy(item => GetOrderKey(idSelector(item), seed))];
    }

    private static long GetQuestionSeed(uint shuffleKey) => (shuffleKey * 1103515245L + 12345L) % 2147483647L;

    private static long GetOptionSeed(uint shuffleKey, uint questionId) => (shuffleKey * 1103515245L + questionId * 22695477L + 12345L) % 2147483647L;

    private static long GetOrderKey(uint entityId, long seed) => (entityId % 2147483647L * 2654435761L + seed) % 2147483647L;

    private static IQueryable<T> ApplyOrderBy<T>(IQueryable<T> query, Expression<Func<T, uint>> idSelector, long seed)
    {
        var parameter = idSelector.Parameters[0];
        Expression idAsLong = Expression.Convert(idSelector.Body, typeof(long));

        Expression modPrime = Expression.Modulo(idAsLong, Expression.Constant(2147483647L));
        Expression multiplied = Expression.Multiply(modPrime, Expression.Constant(2654435761L));
        Expression addedSeed = Expression.Add(multiplied, Expression.Constant(seed));
        Expression orderKeyBody = Expression.Modulo(addedSeed, Expression.Constant(2147483647L));

        var orderKeyLambda = Expression.Lambda<Func<T, long>>(orderKeyBody, parameter);
        return query.OrderBy(orderKeyLambda);
    }
}