using System.Collections.Frozen;
using System.Reflection;

namespace Backend.Extensions;

[AttributeUsage(AttributeTargets.Property)]
public sealed class FilterableAttribute : Attribute;

[AttributeUsage(AttributeTargets.Property)]
public sealed class SortableAttribute : Attribute;

internal static class QueryPolicyCache<T> {
    public static readonly FrozenSet<string> FilterableProperties = typeof(T).GetProperties(BindingFlags.Instance | BindingFlags.Public)
        .Where(p => p.IsDefined(typeof(FilterableAttribute), false))
        .Select(p => p.Name)
        .ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    public static readonly FrozenSet<string> SortableProperties = typeof(T).GetProperties(BindingFlags.Instance | BindingFlags.Public)
        .Where(p => p.IsDefined(typeof(SortableAttribute), false))
        .Select(p => p.Name)
        .ToFrozenSet(StringComparer.OrdinalIgnoreCase);
}