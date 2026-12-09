using Backend.Exceptions;
using Backend.Extensions;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;

namespace Backend.UnitTests.Extensions;

public sealed class QueryableExtensionsTests {
    private sealed class SampleItem {
        public uint Id { get; init; }
        public string Title { get; init; } = string.Empty;
        public int Priority { get; init; }
        public UserRole Role { get; init; }
        public decimal Price { get; init; }
        public Guid Code { get; init; }
        public DateTime CreatedAt { get; init; }
        public int? OptionalScore { get; init; }
        public string[] Tags { get; init; } = [];
    }

    private static readonly SampleItem[] SeedItems = [
        new() { Id = 3, Title = "Alpha C#", Priority = 2, Role = UserRole.Admin, Price = 10.5m, Code = Guid.Parse("11111111-1111-1111-1111-111111111111"), CreatedAt = new DateTime(2026, 1, 3, 0, 0, 0, DateTimeKind.Utc), OptionalScore = 10 },
        new() { Id = 1, Title = "Beta SQL", Priority = 2, Role = UserRole.Student, Price = 5.0m, Code = Guid.Parse("22222222-2222-2222-2222-222222222222"), CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), OptionalScore = 20 },
        new() { Id = 2, Title = "Gamma C#", Priority = 1, Role = UserRole.Instructor, Price = 20.0m, Code = Guid.Parse("33333333-3333-3333-3333-333333333333"), CreatedAt = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc), OptionalScore = 30 }
    ];

    [Fact]
    public void OrderByProperty_DefaultsToIdAndAppliesIdTieBreaker()
    {
        var defaultSorted = SeedItems.AsQueryable().OrderByProperty(null).Select(x => x.Id).ToArray();
        defaultSorted.ShouldBe([1u, 2u, 3u]);

        var byPriorityAsc = SeedItems.AsQueryable().OrderByProperty(new SortingMetadata { SortBy = "priority", IsDescending = false }).Select(x => x.Id).ToArray();
        // Priority 1 -> Id 2; Priority 2 tied -> tie-broken by Id asc (1, then 3)
        byPriorityAsc.ShouldBe([2u, 1u, 3u]);

        var byPriorityDesc = SeedItems.AsQueryable().OrderByProperty(new SortingMetadata { SortBy = "Priority", IsDescending = true }).Select(x => x.Id).ToArray();
        // Priority 2 tied -> tie-broken by Id asc (1, then 3); then Priority 1 -> Id 2
        byPriorityDesc.ShouldBe([1u, 3u, 2u]);

        var byTitleDesc = SeedItems.AsQueryable().OrderByProperty(new SortingMetadata { SortBy = "Title", IsDescending = true }).Select(x => x.Id).ToArray();
        byTitleDesc.ShouldBe([2u, 1u, 3u]);
    }

    [Fact]
    public void OrderByProperty_RejectsUnknownOrNonSortableProperties()
    {
        Should.Throw<InvalidSortException>(() => SeedItems.AsQueryable().OrderByProperty(new SortingMetadata { SortBy = "DoesNotExist" }))
            .SortBy.ShouldBe("DoesNotExist");

        Should.Throw<InvalidSortException>(() => SeedItems.AsQueryable().OrderByProperty(new SortingMetadata { SortBy = "Tags" }))
            .SortBy.ShouldBe("Tags");
    }

    [Fact]
    public void Filter_AppliesStringContainsValueEqualityAndMultipleCombinedFilters()
    {
        // Null/empty/whitespace values are no-ops
        SeedItems.AsQueryable().Filter(null).Count().ShouldBe(3);
        SeedItems.AsQueryable().Filter(new Dictionary<string, string> { ["Title"] = "   " }).Count().ShouldBe(3);

        // String contains
        SeedItems.AsQueryable().Filter(new Dictionary<string, string> { ["title"] = "C#" }).Select(x => x.Id).OrderBy(x => x).ToArray()
            .ShouldBe([2u, 3u]);

        // Combined string + int + enum + decimal + guid + nullable value type
        var combined = SeedItems.AsQueryable().Filter(new Dictionary<string, string> {
            ["Title"] = "C#",
            ["Priority"] = "2",
            ["Role"] = "Admin",
            ["Price"] = "10.5",
            ["Code"] = "11111111-1111-1111-1111-111111111111",
            ["OptionalScore"] = "10"
        }).ToArray();

        combined.ShouldHaveSingleItem().Id.ShouldBe(3u);
    }

    [Theory]
    [InlineData("UnknownProp", "abc")]
    [InlineData("Priority", "not-an-int")]
    [InlineData("Priority", "999999999999999999999")]
    [InlineData("Role", "NotARole")]
    [InlineData("Code", "not-a-guid")]
    public void Filter_InvalidPropertyOrValue_ThrowsInvalidFilterException(string key, string value)
    {
        var ex = Should.Throw<InvalidFilterException>(() =>
            SeedItems.AsQueryable().Filter(new Dictionary<string, string> { [key] = value }));
        ex.FilterParam.ShouldBe(key);
    }
}
