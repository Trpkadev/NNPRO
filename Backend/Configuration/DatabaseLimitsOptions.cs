using System.ComponentModel.DataAnnotations;

namespace Backend.Configuration;

public sealed record DatabaseLimitsOptions {
    [Range(1, int.MaxValue)]
    public int MaxItemsLoadedWithoutPagination { get; init; } = 100;
}