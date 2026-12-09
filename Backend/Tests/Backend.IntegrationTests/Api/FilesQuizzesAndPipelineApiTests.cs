using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Backend.Data;
using Backend.IntegrationTests.Infrastructure;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Backend.IntegrationTests.Api;

[Collection(IntegrationTestCollection.Name)]
public sealed class FilesQuizzesAndPipelineApiTests(IntegrationTestFixture fixture) {
    [Fact]
    public async Task FileController_SupportsMultipartUploadMetadataRangeDownloadAndDelete()
    {
        await fixture.ResetStateAsync();
        await using var factory = fixture.CreateWebApplicationFactory();

        var (_, instToken) = await ApiTestHelpers.CreateUserAndTokenAsync(factory, UserRole.Instructor);
        using var client = ApiTestHelpers.CreateAuthenticatedClient(factory, instToken);

        byte[] content = Encoding.UTF8.GetBytes("0123456789ABCDEF");
        using var form = new MultipartFormDataContent();
        using var payload = new ByteArrayContent(content);
        payload.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        form.Add(payload, "file", "range-test.txt");

        var uploadResp = await client.PostAsync("/api/files", form);
        uploadResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        uint fileId = (await ApiTestHelpers.ReadWrapperAsync<uint>(uploadResp)).Data;

        // Metadata
        var metaResp = await client.GetAsync($"/api/files/{fileId}");
        metaResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ApiTestHelpers.ReadWrapperAsync<FileResponseDto>(metaResp)).Data.FileName.ShouldBe("range-test.txt");

        // Full download
        var fullResp = await client.GetAsync($"/api/files/{fileId}/download");
        fullResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await fullResp.Content.ReadAsByteArrayAsync()).ShouldBe(content);

        // HTTP Range download -> 206 Partial Content
        using var rangeReq = new HttpRequestMessage(HttpMethod.Get, $"/api/files/{fileId}/download");
        rangeReq.Headers.Range = new RangeHeaderValue(0, 3);
        var rangeResp = await client.SendAsync(rangeReq);
        rangeResp.StatusCode.ShouldBe(HttpStatusCode.PartialContent);
        (await rangeResp.Content.ReadAsStringAsync()).ShouldBe("0123");

        // Delete
        (await client.DeleteAsync($"/api/files/{fileId}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await client.GetAsync($"/api/files/{fileId}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task QuizAndQuestionControllers_FullEditorAndStudentAttemptLifecycleOverHttp()
    {
        await fixture.ResetStateAsync();
        await using var factory = fixture.CreateWebApplicationFactory();

        var (instructor, instToken) = await ApiTestHelpers.CreateUserAndTokenAsync(factory, UserRole.Instructor);
        var (student, studToken) = await ApiTestHelpers.CreateUserAndTokenAsync(factory, UserRole.Student);

        uint sectionId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var instEntity = await db.Users.FindAsync(instructor.Id);
            var studEntity = await db.Users.FindAsync(student.Id);
            var course = await TestDataFactory.AddCourseAsync(db, instructors: [instEntity!]);
            await TestDataFactory.AddEnrollmentAsync(db, studEntity!, course);
            sectionId = (await TestDataFactory.AddSectionAsync(db, course)).Id;
        }

        using var instClient = ApiTestHelpers.CreateAuthenticatedClient(factory, instToken);
        using var studClient = ApiTestHelpers.CreateAuthenticatedClient(factory, studToken);

        // Create & update quiz
        var createQuizResp = await instClient.PostAsJsonAsync("/api/quizzes", new CreateQuizRequestDto("HTTP Quiz", sectionId, 3, 300, 50m, false, false));
        createQuizResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        uint quizId = (await ApiTestHelpers.ReadWrapperAsync<uint>(createQuizResp)).Data;

        (await instClient.PutAsJsonAsync($"/api/quizzes/{quizId}", new CreateQuizRequestDto("HTTP Quiz v2", sectionId, 3, 300, 50m, false, false))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Create & update question & options
        var createQResp = await instClient.PostAsJsonAsync("/api/questions", new CreateQuestionRequestDto("Capital of CZ?", null, QuestionType.SingleChoice, 10, quizId));
        createQResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        uint qId = (await ApiTestHelpers.ReadWrapperAsync<uint>(createQResp)).Data;

        (await instClient.PutAsJsonAsync($"/api/questions/{qId}", new UpdateQuestionRequestDto("Capital of Czechia?", null, QuestionType.SingleChoice, 10, quizId))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await instClient.GetAsync($"/api/questions/{qId}")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var opt1Resp = await instClient.PostAsJsonAsync($"/api/questions/{qId}/options", new CreateAnswerOptionRequestDto("Prague", null, true));
        opt1Resp.StatusCode.ShouldBe(HttpStatusCode.Created);
        uint opt1Id = (await ApiTestHelpers.ReadWrapperAsync<uint>(opt1Resp)).Data;

        var opt2Resp = await instClient.PostAsJsonAsync($"/api/questions/{qId}/options", new CreateAnswerOptionRequestDto("Brno", null, false));
        uint opt2Id = (await ApiTestHelpers.ReadWrapperAsync<uint>(opt2Resp)).Data;

        (await instClient.PutAsJsonAsync($"/api/questions/{qId}/options/{opt2Id}", new UpdateAnswerOptionRequestDto("Ostrava", null, false))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await instClient.GetAsync($"/api/questions/{qId}/options/editor?page=1&pageSize=10")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await instClient.GetAsync($"/api/quizzes/{quizId}/editor")).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Student starts attempt, reads quiz/questions/options, submits attempt, inspects result
        var startResp = await studClient.PostAsJsonAsync("/api/quizzes/attempt/start", new StartAttemptRequestDto(quizId));
        startResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        uint attemptId = (await ApiTestHelpers.ReadWrapperAsync<uint>(startResp)).Data;

        (await studClient.GetAsync($"/api/quizzes/{quizId}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await studClient.GetAsync($"/api/quizzes/{quizId}/questions?page=1&pageSize=10")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await studClient.GetAsync($"/api/questions/{qId}/options?page=1&pageSize=10")).StatusCode.ShouldBe(HttpStatusCode.OK);

        string answersJson = JsonSerializer.Serialize(new Dictionary<uint, uint[]> { [qId] = [opt1Id] });
        var endResp = await studClient.PostAsJsonAsync("/api/quizzes/attempt/end", new EndAttemptRequestDto(attemptId, answersJson));
        endResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        var attemptResult = (await ApiTestHelpers.ReadWrapperAsync<QuizAttemptDetailResponseDto>(endResp)).Data;
        attemptResult.ScorePercent.ShouldBe(100m);
        attemptResult.IsPassed.ShouldBeTrue();

        (await studClient.GetAsync($"/api/quizzes/attempt/{attemptId}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await studClient.GetAsync($"/api/quizzes/{quizId}/my-attempts?page=1&pageSize=10")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await instClient.GetAsync($"/api/quizzes/{quizId}/attempts?page=1&pageSize=10")).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Deleting quiz/question with student attempts -> 409 Conflict
        (await instClient.DeleteAsync($"/api/quizzes/{quizId}")).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await instClient.DeleteAsync($"/api/questions/{qId}")).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await instClient.DeleteAsync($"/api/questions/{qId}/options/{opt1Id}")).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Pipeline_EnforcesRouteConstraintsPagingValidationLocalizationCorsAndRateLimiting()
    {
        await fixture.ResetStateAsync();
        await using var factory = fixture.CreateWebApplicationFactory(simulatedClientIp: "203.0.113.55");
        var (_, adminToken) = await ApiTestHelpers.CreateUserAndTokenAsync(factory, UserRole.Admin);
        using var adminClient = ApiTestHelpers.CreateAuthenticatedClient(factory, adminToken);

        // 1. :uint route constraint rejects non-uint with 404
        (await adminClient.GetAsync("/api/courses/not-a-uint")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // 2. [RequiresPaging] missing page/pageSize -> 400 ValidationProblemDetails with traceId
        var missingPaging = await adminClient.GetAsync("/api/courses");
        missingPaging.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var pagingProblem = await missingPaging.Content.ReadFromJsonAsync<ValidationProblemDetails>(ApiTestHelpers.JsonOptions);
        pagingProblem!.Extensions.ShouldContainKey("traceId");

        // 3. Invalid filter & invalid sort -> 400 ProblemDetails
        (await adminClient.GetAsync("/api/courses?page=1&pageSize=10&Filters=badField=123")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await adminClient.GetAsync("/api/courses?page=1&pageSize=10&sortBy=badSort")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // 4. Localization: Accept-Language cs vs en changes error detail text
        using var enReq = new HttpRequestMessage(HttpMethod.Get, "/api/courses/999999");
        enReq.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue("en"));
        var enProblem = await (await adminClient.SendAsync(enReq)).Content.ReadFromJsonAsync<ProblemDetails>(ApiTestHelpers.JsonOptions);

        using var csReq = new HttpRequestMessage(HttpMethod.Get, "/api/courses/999999");
        csReq.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue("cs"));
        var csProblem = await (await adminClient.SendAsync(csReq)).Content.ReadFromJsonAsync<ProblemDetails>(ApiTestHelpers.JsonOptions);

        enProblem!.Detail.ShouldNotBe(csProblem!.Detail);

        // 5. CORS "Frontend" policy adds headers for allowed origin and omits for disallowed
        using var allowedCors = new HttpRequestMessage(HttpMethod.Get, "/health");
        allowedCors.Headers.Add("Origin", BackendWebApplicationFactory.AllowedOrigin);
        var allowedCorsResp = await adminClient.SendAsync(allowedCors);
        allowedCorsResp.Headers.TryGetValues("Access-Control-Allow-Origin", out var allowedVal).ShouldBeTrue();
        allowedVal!.Single().ShouldBe(BackendWebApplicationFactory.AllowedOrigin);

        using var blockedCors = new HttpRequestMessage(HttpMethod.Get, "/health");
        blockedCors.Headers.Add("Origin", "https://disallowed.test.local");
        var blockedCorsResp = await adminClient.SendAsync(blockedCors);
        blockedCorsResp.Headers.Contains("Access-Control-Allow-Origin").ShouldBeFalse();

        // 6. Rate limiting ("AuthPolicy": 10 req/min per IP -> 11th returns 429 with Retry-After)
        using var anonClient = factory.CreateClient();
        for (int i = 0; i < 10; i++)
        {
            var resp = await anonClient.PostAsJsonAsync("/api/auth/login", new LoginRequestDto("nobody", null, "Password123!"));
            resp.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        var rateLimited = await anonClient.PostAsJsonAsync("/api/auth/login", new LoginRequestDto("nobody", null, "Password123!"));
        rateLimited.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        rateLimited.Headers.Contains("Retry-After").ShouldBeTrue();
    }
}
