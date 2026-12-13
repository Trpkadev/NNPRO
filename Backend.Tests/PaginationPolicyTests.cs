using Backend.Configuration;
using Backend.Services.Collaborators;
using Microsoft.Extensions.Options;

namespace Backend.Tests;

public class PaginationPolicyTests {
    [Fact]
    public void Exposes_configured_max_unpaged_items()
    {
        var policy = new PaginationPolicy(
            Options.Create(new DatabaseLimitsOptions { MaxItemsLoadedWithoutPagination = 123 }));

        Assert.Equal(123, policy.MaxUnpagedItems);
    }
}
