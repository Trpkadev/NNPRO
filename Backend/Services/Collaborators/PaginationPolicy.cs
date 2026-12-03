using Backend.Configuration;
using Backend.Services.Collaborators.Interfaces;
using Microsoft.Extensions.Options;

namespace Backend.Services.Collaborators;

public sealed class PaginationPolicy(IOptions<DatabaseLimitsOptions> options) : IPaginationPolicy {
    public int MaxUnpagedItems => options.Value.MaxItemsLoadedWithoutPagination;
}