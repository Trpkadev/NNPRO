using Backend.Exceptions;
using Backend.Extensions;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;

namespace Backend.Tests;

public class QueryableExtensionsTests {

    private static readonly SampleItem[] Items = [
        new() { Id = 3, Title = "Alpha C#", Priority = 2, Role = UserRole.Admin },
        new() { Id = 1, Title = "Beta SQL", Priority = 2, Role = UserRole.Student },
        new() { Id = 2, Title = "Gamma C#", Priority = 1, Role = UserRole.Instructor }
    ];

    [Fact]
    public void OrderByProperty_defaults_to_id_and_tie_breaks()
    {
        uint[] byId = Items.AsQueryable().OrderByProperty(null).Select(x => x.Id).ToArray();
        Assert.Equal([1u, 2u, 3u], byId);

        uint[] byPriority = [
            .. Items.AsQueryable()
                .OrderByProperty(new SortingMetadata { SortBy = "priority", IsDescending = false })
                .Select(x => x.Id)
        ];
        Assert.Equal([2u, 1u, 3u], byPriority);

        uint[] byTitleDesc = [
            .. Items.AsQueryable()
                .OrderByProperty(new SortingMetadata { SortBy = "Title", IsDescending = true })
                .Select(x => x.Id)
        ];
        Assert.Equal([2u, 1u, 3u], byTitleDesc);
    }

    [Fact]
    public void OrderByProperty_rejects_unknown_or_unsortable()
    {
        Assert.Equal("DoesNotExist", Assert.Throws<InvalidSortException>(() => Items.AsQueryable().OrderByProperty(new SortingMetadata { SortBy = "DoesNotExist" }).ToArray()).SortBy);

        Assert.Equal("Tags", Assert.Throws<InvalidSortException>(() => Items.AsQueryable().OrderByProperty(new SortingMetadata { SortBy = "Tags" }).ToArray()).SortBy);
    }

    [Fact]
    public void Filter_combines_fields_and_ignores_blank_values()
    {
        Assert.Equal(3, Items.AsQueryable().Filter(null).Count());
        Assert.Equal(3, Items.AsQueryable().Filter(new Dictionary<string, string> { ["Title"] = "  " }).Count());

        var hit = Items.AsQueryable().Filter(new Dictionary<string, string> {
            ["Priority"] = "2",
            ["Role"] = "Admin"
        }).Single();

        Assert.Equal(3u, hit.Id);
    }

    [Fact]
    public void Filter_rejects_bad_property_or_value()
    {
        Assert.ThrowsAny<Exception>(() => Items.AsQueryable().Filter(new Dictionary<string, string> { ["UnknownProp"] = "x" }).ToArray());

        var badValue = Assert.Throws<InvalidFilterException>(() => Items.AsQueryable().Filter(new Dictionary<string, string> { ["Priority"] = "nope" }).ToArray());
        Assert.Equal("Priority", badValue.FilterParam);

        var badEnum = Assert.Throws<InvalidFilterException>(() => Items.AsQueryable().Filter(new Dictionary<string, string> { ["Role"] = "NotARole" }).ToArray());
        Assert.Equal("Role", badEnum.FilterParam);
    }

    private sealed class SampleItem {
        [Sortable] public uint Id { get; init; }

        // ReSharper disable once UnusedAutoPropertyAccessor.Local
        [Sortable] [Filterable] public string Title { get; init; } = "";

        // ReSharper disable once UnusedAutoPropertyAccessor.Local
        [Sortable] [Filterable] public int Priority { get; init; }

        // ReSharper disable once UnusedAutoPropertyAccessor.Local
        [Sortable] [Filterable] public UserRole Role { get; init; }

        // ReSharper disable once UnusedMember.Local
        public string[] Tags { get; init; } = [];
    }
}