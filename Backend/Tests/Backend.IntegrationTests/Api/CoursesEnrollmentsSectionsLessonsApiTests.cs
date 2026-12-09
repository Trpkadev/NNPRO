using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Backend.IntegrationTests.Infrastructure;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;

namespace Backend.IntegrationTests.Api;

[Collection(IntegrationTestCollection.Name)]
public sealed class CoursesEnrollmentsSectionsLessonsApiTests(IntegrationTestFixture fixture) {
    [Fact]
    public async Task EndToEndCourseEnrollmentSectionLessonUserAndAdminFlow_WorksOverHttp()
    {
        await fixture.ResetStateAsync();
        await using var factory = fixture.CreateWebApplicationFactory();

        var (admin, adminToken) = await ApiTestHelpers.CreateUserAndTokenAsync(factory, UserRole.Admin, "admin_e2e");
        var (instructor, instToken) = await ApiTestHelpers.CreateUserAndTokenAsync(factory, UserRole.Instructor, "inst_e2e");
        var (student, studToken) = await ApiTestHelpers.CreateUserAndTokenAsync(factory, UserRole.Student, "stud_e2e", "StudentPass123!");
        var (student2, _) = await ApiTestHelpers.CreateUserAndTokenAsync(factory, UserRole.Student, "stud2_e2e");

        using var adminClient = ApiTestHelpers.CreateAuthenticatedClient(factory, adminToken);
        using var instClient = ApiTestHelpers.CreateAuthenticatedClient(factory, instToken);
        using var studClient = ApiTestHelpers.CreateAuthenticatedClient(factory, studToken);

        // 1. CourseController: create, update, instructors, manageable, admin list, thumbnails with Filters (JSON & key=value)
        var createCourseResp = await instClient.PostAsJsonAsync("/api/courses", new CourseCreateRequestDto("NET 10 Course", "Deep dive into .NET 10", "JOIN10"));
        createCourseResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        createCourseResp.Headers.Location.ShouldNotBeNull();
        uint courseId = (await ApiTestHelpers.ReadWrapperAsync<uint>(createCourseResp)).Data;

        (await instClient.PutAsJsonAsync($"/api/courses/{courseId}", new CourseUpdateRequestDto("NET 10 Pro", "Deep dive into .NET 10", "JOIN10"))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await instClient.PutAsJsonAsync($"/api/courses/{courseId}/instructors", new CourseUpdateInstructorsRequestDto([instructor.Id]))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await instClient.GetAsync("/api/courses/manageable?page=1&pageSize=10")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await adminClient.GetAsync("/api/courses?page=1&pageSize=10")).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Filter via JSON and via key=value
        var thumbJsonResp = await studClient.GetAsync("""/api/courses/thumbnails?page=1&pageSize=10&maxDescriptionLength=20&Filters={"title":"NET 10"}""");
        thumbJsonResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ApiTestHelpers.ReadWrapperAsync<CourseThumbnailResponseDto[]>(thumbJsonResp)).Data.ShouldHaveSingleItem().Id.ShouldBe(courseId);

        var thumbKvResp = await studClient.GetAsync("/api/courses/thumbnails?page=1&pageSize=10&Filters=title=Pro");
        thumbKvResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ApiTestHelpers.ReadWrapperAsync<CourseThumbnailResponseDto[]>(thumbKvResp)).Data.ShouldHaveSingleItem().Id.ShouldBe(courseId);

        // 2. SectionController & LessonController & FileController (upload + attach)
        var createSecResp = await instClient.PostAsJsonAsync("/api/sections", new CreateSectionRequestDto("Module 1", 1, courseId));
        createSecResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        uint secId = (await ApiTestHelpers.ReadWrapperAsync<uint>(createSecResp)).Data;

        (await instClient.PutAsJsonAsync($"/api/sections/{secId}", new UpdateSectionRequestDto("Module 1 Updated", 1))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await instClient.GetAsync($"/api/sections/{secId}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await instClient.GetAsync($"/api/courses/{courseId}/sections?page=1&pageSize=10")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await instClient.GetAsync($"/api/courses/{courseId}/instructors?page=1&pageSize=10")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var createLessonResp = await instClient.PostAsJsonAsync("/api/lessons", new CreateLessonRequestDto("Lesson 1", "Body text", null, 1, secId));
        createLessonResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        uint lessonId = (await ApiTestHelpers.ReadWrapperAsync<uint>(createLessonResp)).Data;

        (await instClient.PutAsJsonAsync($"/api/lessons/{lessonId}", new CreateLessonRequestDto("Lesson 1+", "Updated body", null, 1, secId))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Upload txt file and attach to lesson
        using var form = new MultipartFormDataContent();
        using var fileContent = new ByteArrayContent(Encoding.UTF8.GetBytes("Hello lesson attachment"));
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        form.Add(fileContent, "file", "notes.txt");
        var uploadResp = await instClient.PostAsync("/api/files", form);
        uploadResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        uint fileId = (await ApiTestHelpers.ReadWrapperAsync<uint>(uploadResp)).Data;

        (await instClient.PostAsJsonAsync("/api/lessons/attachments", new AttachmentRequestDto(lessonId, fileId))).StatusCode.ShouldBe(HttpStatusCode.Created);

        // 3. EnrollmentController & Student learning endpoints
        (await studClient.PostAsJsonAsync("/api/enrollments", new EnrollmentRequestDto(courseId, "JOIN10"))).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await instClient.PostAsJsonAsync("/api/enrollments/forceenroll", new ForceEnrollmentRequestDto(student2.Id, courseId))).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await instClient.GetAsync($"/api/enrollments/{courseId}?page=1&pageSize=10")).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await studClient.GetAsync($"/api/courses/{courseId}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await studClient.GetAsync($"/api/sections/{secId}/lessons?page=1&pageSize=10")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await studClient.GetAsync($"/api/sections/{secId}/quizzes?page=1&pageSize=10")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await studClient.GetAsync($"/api/lessons/{lessonId}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await studClient.GetAsync($"/api/lessons/{lessonId}/attachments?page=1&pageSize=10")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await studClient.PutAsJsonAsync($"/api/lessons/{lessonId}/progress", new UpdateProgressDto(true))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // 4. UserController endpoints
        (await studClient.GetAsync("/api/users/me/courses?page=1&pageSize=10")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await studClient.GetAsync($"/api/users/me/progress/{courseId}?page=1&pageSize=10")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await instClient.GetAsync("/api/users/me/files?page=1&pageSize=10")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await adminClient.GetAsync("/api/users?page=1&pageSize=10")).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await studClient.PutAsJsonAsync("/api/users", new UpdateUserRequestDto("stud_renamed", "stud_renamed@test.local", "StudentPass123!"))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // 5. AdminController endpoints
        (await adminClient.GetAsync($"/api/admin/users/{student2.Id}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await adminClient.PutAsJsonAsync($"/api/admin/users/{student2.Id}", new AdminUpdateUserRequestDto("stud2_adm", "stud2_adm@test.local"))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await adminClient.PutAsJsonAsync($"/api/admin/users/{student2.Id}/role", new UpdateUserRoleRequestDto(UserRole.Instructor))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await adminClient.GetAsync($"/api/admin/users/{student2.Id}/sessions?page=1&pageSize=10")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await adminClient.DeleteAsync($"/api/admin/users/{student2.Id}/sessions/{Guid.NewGuid()}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await adminClient.DeleteAsync($"/api/admin/users/{student2.Id}/sessions")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await adminClient.DeleteAsync("/api/admin/users/999999/sessions")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // 6. Cleanup & Delete endpoints
        (await instClient.DeleteAsync($"/api/enrollments/{courseId}/{student2.Id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await studClient.DeleteAsync($"/api/enrollments/{courseId}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await instClient.DeleteAsync($"/api/lessons/{lessonId}/attachments/{fileId}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await instClient.DeleteAsync($"/api/files/{fileId}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await instClient.DeleteAsync($"/api/lessons/{lessonId}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await instClient.DeleteAsync($"/api/sections/{secId}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await instClient.DeleteAsync($"/api/courses/{courseId}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await adminClient.DeleteAsync($"/api/admin/users/{student2.Id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await studClient.DeleteAsync("/api/users")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }
}
