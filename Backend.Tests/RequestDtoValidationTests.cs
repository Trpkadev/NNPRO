using System.ComponentModel.DataAnnotations;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;

namespace Backend.Tests;

public class RequestDtoValidationTests {
    private static List<ValidationResult> Validate(object instance)
    {
        List<ValidationResult> results = [];
        Validator.TryValidateObject(instance, new ValidationContext(instance), results, validateAllProperties: true);
        return results;
    }

    [Fact]
    public void Login_needs_username_or_email()
    {
        Assert.Empty(Validate(new LoginRequestDto("alice", null, "Password123!")));
        Assert.Empty(Validate(new LoginRequestDto(null, "alice@test.local", "Password123!")));
        Assert.Empty(Validate(new LoginRequestDto("alice", "alice@test.local", "Password123!")));

        Assert.Contains(Validate(new LoginRequestDto(null, null, "Password123!")),
            r => r.ErrorMessage == Resources.ValidationLoginIdentifierRequired);
        Assert.Contains(Validate(new LoginRequestDto("   ", "   ", "Password123!")),
            r => r.ErrorMessage == Resources.ValidationLoginIdentifierRequired);
    }

    [Fact]
    public void Course_upsert_rejects_whitespace_access_key()
    {
        Assert.Empty(Validate(new CourseCreateRequestDto("Title", "Desc", null)));
        Assert.Empty(Validate(new CourseCreateRequestDto("Title", "Desc", "KEY123")));
        Assert.Contains(Validate(new CourseCreateRequestDto("Title", "Desc", "   ")),
            r => r.ErrorMessage == Resources.ValidationCourseAccessKeyWhitespace);
        Assert.Contains(Validate(new CourseUpdateRequestDto("Title", "Desc", "\t ")),
            r => r.ErrorMessage == Resources.ValidationCourseAccessKeyWhitespace);
    }

    [Fact]
    public void RequestQuery_paging_and_sorting_metadata()
    {
        var unpaged = new RequestQuery();
        Assert.Empty(Validate(unpaged));
        Assert.Equal("Id", unpaged.Sorting.SortBy);
        Assert.False(unpaged.Sorting.IsDescending);

        var paged = new RequestQuery {
            Page = 2,
            PageSize = 10,
            SortBy = "Title",
            Descending = true,
            Filters = new Dictionary<string, string> { ["title"] = "C#" }
        };
        Assert.Empty(Validate(paged));
        Assert.Equal("Title", paged.Sorting.SortBy);
        Assert.True(paged.Sorting.IsDescending);
        Assert.Equal("C#", paged.FilterMetadata.AppliedFilters["title"]);

        Assert.Contains(Validate(new RequestQuery { Page = 1 }),
            r => r.ErrorMessage == Resources.ErrorPagingInvalidParams && r.MemberNames.Contains(nameof(RequestQuery.PageSize)));
        Assert.Contains(Validate(new RequestQuery { PageSize = 20 }),
            r => r.ErrorMessage == Resources.ErrorPagingInvalidParams && r.MemberNames.Contains(nameof(RequestQuery.Page)));
    }

    [Fact]
    public void CourseThumbnailRequest_sort_and_paging_rules()
    {
        Assert.Empty(Validate(new CourseThumbnailRequestDto(100) { Page = 1, PageSize = 10, SortBy = "title" }));
        Assert.Empty(Validate(new CourseThumbnailRequestDto(null) { SortBy = "ProgressPercent" }));

        Assert.Contains(Validate(new CourseThumbnailRequestDto(100) { SortBy = "Instructors" }),
            r => r.MemberNames.Contains(nameof(RequestQuery.SortBy)));
        Assert.Contains(Validate(new CourseThumbnailRequestDto(100) { SortBy = "NonExistent" }),
            r => r.MemberNames.Contains(nameof(RequestQuery.SortBy)));
        Assert.Contains(Validate(new CourseThumbnailRequestDto(100) { Page = 1 }),
            r => r.ErrorMessage == Resources.ErrorPagingInvalidParams);
    }

    [Fact]
    public void User_update_dtos_reject_blank_password()
    {
        Assert.Empty(Validate(new UpdateUserRequestDto("alice", "alice@test.local", "OldPassword1!", null)));
        Assert.Empty(Validate(new UpdateUserRequestDto("alice", "alice@test.local", "OldPassword1!", "NewPassword1!")));
        Assert.Contains(Validate(new UpdateUserRequestDto("alice", "alice@test.local", "OldPassword1!", "        ")),
            r => r.ErrorMessage == Resources.ErrorInvalidPassword);

        Assert.Empty(Validate(new AdminUpdateUserRequestDto("alice", "alice@test.local", null)));
        Assert.Contains(Validate(new AdminUpdateUserRequestDto("alice", "alice@test.local", "        ")),
            r => r.ErrorMessage == Resources.ErrorInvalidPassword);
    }

    [Theory]
    [InlineData(1, 10, 0, 0, false, false)]
    [InlineData(1, 10, 1, 1, false, false)]
    [InlineData(1, 10, 25, 3, true, false)]
    [InlineData(2, 10, 25, 3, true, true)]
    [InlineData(3, 10, 25, 3, false, true)]
    [InlineData(4, 10, 25, 3, false, true)]
    public void PaginationMetadata_flags(int page, int pageSize, int totalItems, int expectedTotalPages, bool expectedNext, bool expectedPrev)
    {
        var metadata = new PaginationMetadata { Page = page, PageSize = pageSize, TotalItems = totalItems };

        Assert.Equal(expectedTotalPages, metadata.TotalPages);
        Assert.Equal(expectedNext, metadata.HasNextPage);
        Assert.Equal(expectedPrev, metadata.HasPreviousPage);
    }
}
