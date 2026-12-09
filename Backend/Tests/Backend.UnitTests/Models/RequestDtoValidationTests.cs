using System.ComponentModel.DataAnnotations;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;

namespace Backend.UnitTests.Models;

public sealed class RequestDtoValidationTests {
    private static List<ValidationResult> Validate(object instance)
    {
        List<ValidationResult> results = [];
        Validator.TryValidateObject(instance, new ValidationContext(instance), results, validateAllProperties: true);
        return results;
    }

    [Fact]
    public void LoginRequestDto_RequiresAtLeastUsernameOrEmail()
    {
        Validate(new LoginRequestDto("alice", null, "Password123!")).ShouldBeEmpty();
        Validate(new LoginRequestDto(null, "alice@test.local", "Password123!")).ShouldBeEmpty();
        Validate(new LoginRequestDto("alice", "alice@test.local", "Password123!")).ShouldBeEmpty();

        Validate(new LoginRequestDto(null, null, "Password123!"))
            .ShouldContain(r => r.ErrorMessage == Resources.ValidationLoginIdentifierRequired);

        Validate(new LoginRequestDto("   ", "   ", "Password123!"))
            .ShouldContain(r => r.ErrorMessage == Resources.ValidationLoginIdentifierRequired);
    }

    [Fact]
    public void CourseUpsertRequestDtos_RejectWhitespaceOnlyAccessKey()
    {
        Validate(new CourseCreateRequestDto("Title", "Desc", null)).ShouldBeEmpty();
        Validate(new CourseCreateRequestDto("Title", "Desc", "KEY123")).ShouldBeEmpty();
        Validate(new CourseCreateRequestDto("Title", "Desc", "   "))
            .ShouldContain(r => r.ErrorMessage == Resources.ValidationCourseAccessKeyWhitespace);

        Validate(new CourseUpdateRequestDto("Title", "Desc", "\t "))
            .ShouldContain(r => r.ErrorMessage == Resources.ValidationCourseAccessKeyWhitespace);
    }

    [Fact]
    public void RequestQuery_RequiresPageAndPageSizeTogetherAndBuildsMetadata()
    {
        var unpaged = new RequestQuery();
        Validate(unpaged).ShouldBeEmpty();
        unpaged.Sorting.SortBy.ShouldBe("Id");
        unpaged.Sorting.IsDescending.ShouldBeFalse();

        var paged = new RequestQuery { Page = 2, PageSize = 10, SortBy = "Title", Descending = true, Filters = new Dictionary<string, string> { ["title"] = "C#" } };
        Validate(paged).ShouldBeEmpty();
        paged.Sorting.SortBy.ShouldBe("Title");
        paged.Sorting.IsDescending.ShouldBeTrue();
        paged.FilterMetadata.AppliedFilters["title"].ShouldBe("C#");

        var onlyPage = new RequestQuery { Page = 1 };
        Validate(onlyPage).ShouldContain(r => r.ErrorMessage == Resources.ErrorPagingInvalidParams && r.MemberNames.Contains(nameof(RequestQuery.PageSize)));

        var onlyPageSize = new RequestQuery { PageSize = 20 };
        Validate(onlyPageSize).ShouldContain(r => r.ErrorMessage == Resources.ErrorPagingInvalidParams && r.MemberNames.Contains(nameof(RequestQuery.Page)));
    }

    [Fact]
    public void CourseThumbnailRequestDto_ValidatesSortPropertyAndBasePaging()
    {
        Validate(new CourseThumbnailRequestDto(100) { Page = 1, PageSize = 10, SortBy = "title" }).ShouldBeEmpty();
        Validate(new CourseThumbnailRequestDto(null) { SortBy = "ProgressPercent" }).ShouldBeEmpty();

        // Array property "Instructors" is not allowed for sorting
        Validate(new CourseThumbnailRequestDto(100) { SortBy = "Instructors" })
            .ShouldContain(r => r.MemberNames.Contains(nameof(RequestQuery.SortBy)));

        Validate(new CourseThumbnailRequestDto(100) { SortBy = "NonExistent" })
            .ShouldContain(r => r.MemberNames.Contains(nameof(RequestQuery.SortBy)));

        // Inherits RequestQuery paging validation
        Validate(new CourseThumbnailRequestDto(100) { Page = 1 })
            .ShouldContain(r => r.ErrorMessage == Resources.ErrorPagingInvalidParams);
    }

    [Fact]
    public void UserUpdateRequestDtos_RejectWhitespacePasswordWhenProvided()
    {
        Validate(new UpdateUserRequestDto("alice", "alice@test.local", "OldPassword1!", null)).ShouldBeEmpty();
        Validate(new UpdateUserRequestDto("alice", "alice@test.local", "OldPassword1!", "NewPassword1!")).ShouldBeEmpty();
        Validate(new UpdateUserRequestDto("alice", "alice@test.local", "OldPassword1!", "        "))
            .ShouldContain(r => r.ErrorMessage == Resources.ErrorInvalidPassword);

        Validate(new AdminUpdateUserRequestDto("alice", "alice@test.local", null)).ShouldBeEmpty();
        Validate(new AdminUpdateUserRequestDto("alice", "alice@test.local", "        "))
            .ShouldContain(r => r.ErrorMessage == Resources.ErrorInvalidPassword);
    }

    [Theory]
    [InlineData(1, 10, 0, 0, false, false)]
    [InlineData(1, 10, 1, 1, false, false)]
    [InlineData(1, 10, 25, 3, true, false)]
    [InlineData(2, 10, 25, 3, true, true)]
    [InlineData(3, 10, 25, 3, false, true)]
    [InlineData(4, 10, 25, 3, false, true)]
    public void PaginationMetadata_ComputesDerivedFlagsCorrectly(
        int page, int pageSize, int totalItems, int expectedTotalPages, bool expectedNext, bool expectedPrev)
    {
        var metadata = new PaginationMetadata { Page = page, PageSize = pageSize, TotalItems = totalItems };

        metadata.TotalPages.ShouldBe(expectedTotalPages);
        metadata.HasNextPage.ShouldBe(expectedNext);
        metadata.HasPreviousPage.ShouldBe(expectedPrev);
    }
}
