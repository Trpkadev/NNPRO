using System.Collections.Concurrent;
using System.ComponentModel;
using System.Linq.Expressions;
using System.Reflection;
using Backend.Exceptions;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Microsoft.EntityFrameworkCore;

namespace Backend.Extensions;

public static class QueryableExtensions {
    private static readonly ConcurrentDictionary<Type, IReadOnlyDictionary<string, PropertyInfo>> PropertyCache = new();

    private static IReadOnlyDictionary<string, PropertyInfo> GetProperties(Type type) => PropertyCache.GetOrAdd(type, static key => key.GetProperties(BindingFlags.Instance | BindingFlags.Public).ToDictionary(property => property.Name, property => property, StringComparer.OrdinalIgnoreCase));

    private static IQueryable<T> OrderByProperty<T>(this IQueryable<T> source, string? propertyName, bool? descending)
    {
        if (string.IsNullOrWhiteSpace(propertyName))
            propertyName = "Id";

        GetProperties(typeof(T)).TryGetValue(propertyName, out var property);

        if (property is null || !QueryPolicyCache<T>.SortableProperties.Contains(property.Name) || !IsSortableProperty(property))
            throw new InvalidSortException(propertyName);

        var parameter = Expression.Parameter(typeof(T), "x");
        var propertyAccess = Expression.Property(parameter, property);
        var selector = Expression.Lambda(propertyAccess, parameter);

        string methodName = descending ?? false ? nameof(Queryable.OrderByDescending) : nameof(Queryable.OrderBy);

        Expression resultExpression = Expression.Call(typeof(Queryable), methodName, [typeof(T), property.PropertyType], source.Expression, Expression.Quote(selector));

        if (string.Equals(property.Name, "Id", StringComparison.OrdinalIgnoreCase)
            || !GetProperties(typeof(T)).TryGetValue("Id", out var idProperty)
            || !IsSortableProperty(idProperty))
            return source.Provider.CreateQuery<T>(resultExpression);

        var idAccess = Expression.Property(parameter, idProperty);
        var idSelector = Expression.Lambda(idAccess, parameter);
        resultExpression = Expression.Call(typeof(Queryable), nameof(Queryable.ThenBy), [typeof(T), idProperty.PropertyType], resultExpression, Expression.Quote(idSelector));

        return source.Provider.CreateQuery<T>(resultExpression);
    }

    private static bool IsSortableProperty(PropertyInfo property)
    {
        if (property.GetMethod is null || property.GetIndexParameters().Length > 0)
            return false;

        var propertyType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        return propertyType.IsPrimitive
               || propertyType.IsEnum
               || propertyType == typeof(string)
               || propertyType == typeof(decimal)
               || propertyType == typeof(DateTime)
               || propertyType == typeof(DateTimeOffset)
               || propertyType == typeof(DateOnly)
               || propertyType == typeof(TimeOnly)
               || propertyType == typeof(TimeSpan)
               || propertyType == typeof(Guid);
    }

    /// <summary>
    ///     Applies dynamic sorting by property name.
    /// </summary>
    public static IQueryable<T> OrderByProperty<T>(this IQueryable<T> source, SortingMetadata? sortingMetadata) => source.OrderByProperty(sortingMetadata?.SortBy, sortingMetadata?.IsDescending);

    /// <summary>
    ///     Applies pagination, or requires pagination when the result exceeds the configured limit.
    /// </summary>
    public async static Task<(T[] Items, PaginationMetadata Metadata)> ToPagedResultAsync<T>(this IQueryable<T> query, RequestQuery request, int maxItemsWithoutPagination, CancellationToken ct)
    {
        int totalItems = await query.CountAsync(ct);
        (int skip, int take, var metadata) = BuildPagination(totalItems, request, maxItemsWithoutPagination);

        if (take == 0)
            return ([], metadata);

        var items = request is { Page: not null, PageSize: not null }
            ? await query.Skip(skip).Take(take).ToArrayAsync(ct)
            : await query.ToArrayAsync(ct);

        return (items, metadata);
    }

    public async static Task<(T[] Items, PaginationMetadata Metadata)> ToShuffledPagedResultAsync<T>(this IQueryable<T> filteredQuery, Expression<Func<T, uint>> idSelector, Func<IReadOnlyList<uint>, IReadOnlyList<uint>> shuffleIds, RequestQuery request, int maxItemsWithoutPagination, CancellationToken ct)
    {
        uint[] allIds = await filteredQuery.Select(idSelector).ToArrayAsync(ct);

        var shuffledIds = shuffleIds(allIds);

        (int skip, int take, var metadata) = BuildPagination(shuffledIds.Count, request, maxItemsWithoutPagination);
        if (take == 0)
            return ([], metadata);

        uint[] pageIds = [.. shuffledIds.Skip(skip).Take(take)];

        Expression<Func<uint, bool>> containsTemplate = id => pageIds.Contains(id);
        var predicateBody = new ParameterReplaceVisitor(containsTemplate.Parameters[0], idSelector.Body).Visit(containsTemplate.Body);
        var predicate = Expression.Lambda<Func<T, bool>>(predicateBody, idSelector.Parameters[0]);

        var pageItems = await filteredQuery.Where(predicate).ToArrayAsync(ct);

        var getId = idSelector.Compile();
        var orderById = new Dictionary<uint, int>(pageIds.Length);
        for (int i = 0; i < pageIds.Length; i++)
            orderById[pageIds[i]] = i;

        Array.Sort(pageItems, (a, b) => orderById[getId(a)].CompareTo(orderById[getId(b)]));

        return (pageItems, metadata);
    }

    private static (int Skip, int Take, PaginationMetadata Metadata) BuildPagination(int totalItems, RequestQuery request, int maxItemsWithoutPagination)
    {
        if (request is not { Page: {} page, PageSize: {} pageSize })
            return totalItems > maxItemsWithoutPagination ? throw new PaginationNeededException() : (0, totalItems, new PaginationMetadata { Page = 1, PageSize = totalItems, TotalItems = totalItems });

        var metadata = new PaginationMetadata { Page = page, PageSize = pageSize, TotalItems = totalItems };
        if (page > metadata.TotalPages)
            return (0, 0, metadata);

        int skip = (int)((long)(page - 1) * pageSize);
        return (skip, pageSize, metadata);
    }

    /// <summary>
    ///     Dynamically applies filters.
    /// </summary>
    public static IQueryable<T> Filter<T>(this IQueryable<T> source, Dictionary<string, string>? filters)
    {
        if (filters is null || filters.Count == 0)
            return source;

        if (filters.Keys.Any(key => !QueryPolicyCache<T>.FilterableProperties.Contains(key)))
            throw ServiceException.BadRequest(Resources.ErrorInvalidFilterGeneric);

        var entityType = typeof(T);
        var parameter = Expression.Parameter(entityType, "x");
        Expression? combinedExpression = null;

        foreach ((string key, string rawValue) in filters)
        {
            if (string.IsNullOrWhiteSpace(rawValue))
                continue;

            GetProperties(entityType).TryGetValue(key, out var property);
            if (property is null)
                throw new InvalidFilterException(key);

            var propertyAccess = Expression.Property(parameter, property);
            var targetType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;

            object? convertedValue;
            try
            {
                var converter = TypeDescriptor.GetConverter(targetType);
                convertedValue = converter.ConvertFromInvariantString(rawValue);
            }
            catch (Exception exception) when (exception is FormatException or NotSupportedException or ArgumentException or OverflowException)
            {
                throw new InvalidFilterException(key);
            }

            if (convertedValue is null && targetType.IsValueType)
                throw new InvalidFilterException(key);

            var constant = Expression.Constant(convertedValue, targetType);
            Expression filterCondition;

            if (targetType == typeof(string))
            {
                string escaped = ((string)convertedValue!)
                    .Replace(@"\", @"\\", StringComparison.Ordinal)
                    .Replace("%", @"\%", StringComparison.Ordinal)
                    .Replace("_", @"\_", StringComparison.Ordinal);

                var pattern = Expression.Constant($"%{escaped}%", typeof(string));
                var escapeChar = Expression.Constant(@"\", typeof(string));
                var efFunctions = Expression.Property(null, typeof(EF), nameof(EF.Functions));
                var likeMethod = typeof(DbFunctionsExtensions).GetMethod(nameof(DbFunctionsExtensions.Like), [typeof(DbFunctions), typeof(string), typeof(string), typeof(string)])!;
                filterCondition = Expression.Call(null, likeMethod, efFunctions, propertyAccess, pattern, escapeChar);
            }
            else
            {
                Expression adjustedPropertyAccess = property.PropertyType != targetType ? Expression.Convert(propertyAccess, targetType) : propertyAccess;
                filterCondition = Expression.Equal(adjustedPropertyAccess, constant);
            }

            combinedExpression = combinedExpression is null ? filterCondition : Expression.AndAlso(combinedExpression, filterCondition);
        }

        if (combinedExpression is null)
            return source;

        var lambda = Expression.Lambda<Func<T, bool>>(combinedExpression, parameter);
        return source.Where(lambda);
    }

    private sealed class ParameterReplaceVisitor(ParameterExpression source, Expression target) : ExpressionVisitor {
        protected override Expression VisitParameter(ParameterExpression node) => node == source ? target : base.VisitParameter(node);
    }
}