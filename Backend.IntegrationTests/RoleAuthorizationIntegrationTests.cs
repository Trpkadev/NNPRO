using System.Net;
using System.Net.Http.Json;
using Backend.IntegrationTests.Infrastructure;
using Backend.Models.DTOs.Request;
using Backend.Models.Entities;

namespace Backend.IntegrationTests;

[Collection(IntegrationTestCollection.Name)]
public class RoleAuthorizationIntegrationTests(IntegrationTestFixture fixture) {
    [Fact]
    public async Task Anonymous_gets_401_and_wrong_role_gets_403()
    {
        await fixture.ResetStateAsync();
        await using var factory = fixture.CreateWebApplicationFactory();

        using var anon = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/courses?page=1&pageSize=10", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/users/me/courses?page=1&pageSize=10", TestContext.Current.CancellationToken)).StatusCode);

        (_, string studentToken) = await HttpHelpers.CreateUserAndTokenAsync(factory, UserRole.Student);
        using var student = HttpHelpers.AuthedClient(factory, studentToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync("/api/courses?page=1&pageSize=10", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.PostAsJsonAsync("/api/courses", new CourseCreateRequestDto("Nope", "Desc", null), TestContext.Current.CancellationToken)).StatusCode);

        (_, string instructorToken) = await HttpHelpers.CreateUserAndTokenAsync(factory, UserRole.Instructor);
        using var instructor = HttpHelpers.AuthedClient(factory, instructorToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await instructor.PostAsJsonAsync("/api/enrollments", new EnrollmentRequestDto(1, null), TestContext.Current.CancellationToken)).StatusCode);
    }
}