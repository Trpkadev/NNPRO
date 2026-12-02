using Backend.Configuration;
using Backend.Services.Interfaces;
using Microsoft.Extensions.Options;

namespace Backend.Services;

public sealed class PaginationPolicy(IOptions<DatabaseLimitsOptions> options) : IPaginationPolicy {
    public int MaxUnpagedItems => options.Value.MaxItemsLoadedWithoutPagination;
}
