using System.Text.Json;
using Backend.Exceptions;
using Backend.IntegrationTests.Infrastructure;
using Backend.Models.DTOs.Request;
using Backend.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Backend.IntegrationTests.UseCases;

[Collection(IntegrationTestCollection.Name)]
public sealed class QuizQuestionAndAttemptServiceTests(IntegrationTestFixture fixture) {
    [Fact]
    public async Task QuizAndQuestionServices_EnforceEditorRulesOptionConstraintsAndAttemptModificationLocks()
    {
        await fixture.ResetStateAsync();
        var now = new DateTimeOffset(2026, 10, 6, 10, 0, 0, TimeSpan.Zero);
        var fakeTime = new FakeTimeProvider(now);

        await using var db = fixture.CreateDbContext(fakeTime);
        var instructor = await TestDataFactory.AddUserAsync(db, role: UserRole.Instructor);
        var student = await TestDataFactory.AddUserAsync(db, role: UserRole.Student);
        var course = await TestDataFactory.AddCourseAsync(db, instructors: [instructor]);
        await TestDataFactory.AddEnrollmentAsync(db, student, course, now.UtcDateTime);
        var sec = await TestDataFactory.AddSectionAsync(db, course);

        var instBundle = new UseCaseBundle(fixture, db, instructor.Id, fakeTime);
        var studBundle = new UseCaseBundle(fixture, db, student.Id, fakeTime);

        // Create quiz & question & options
        uint quizId = await instBundle.QuizService.CreateAsync(
            new CreateQuizRequestDto("Unit Quiz", sec.Id, MaxAttempts: 2, TimeLimitSeconds: 120, PassingThresholdPercent: 60m, RandomizeQuestions: true, RandomizeAnswers: true),
            CancellationToken.None);

        uint qId = await instBundle.QuestionService.CreateAsync(
            new CreateQuestionRequestDto("2+2=?", null, QuestionType.SingleChoice, 10, quizId), CancellationToken.None);

        uint opt1Id = await instBundle.QuestionService.CreateAnswerOptionAsync(qId, new CreateAnswerOptionRequestDto("4", null, true), CancellationToken.None);
        uint opt2Id = await instBundle.QuestionService.CreateAnswerOptionAsync(qId, new CreateAnswerOptionRequestDto("5", null, false), CancellationToken.None);

        // Duplicate option text -> 400; second correct option on SingleChoice -> 400
        (await Should.ThrowAsync<ServiceException>(() => instBundle.QuestionService.CreateAnswerOptionAsync(
            qId, new CreateAnswerOptionRequestDto("4", null, false), CancellationToken.None))).StatusCode.ShouldBe(400);
        (await Should.ThrowAsync<ServiceException>(() => instBundle.QuestionService.CreateAnswerOptionAsync(
            qId, new CreateAnswerOptionRequestDto("6", null, true), CancellationToken.None))).StatusCode.ShouldBe(400);

        // Update option & read editor views
        await instBundle.QuestionService.UpdateAnswerOptionAsync(qId, opt2Id, new UpdateAnswerOptionRequestDto("Five", null, false), CancellationToken.None);
        var qEditor = await instBundle.QuestionService.GetByIdAsync(qId, CancellationToken.None);
        qEditor.Options.Length.ShouldBe(2);

        var (optEditor, _) = await instBundle.QuestionService.GetOptionsForEditorAsync(qId, new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None);
        optEditor.Length.ShouldBe(2);

        var quizEditor = await instBundle.QuizService.GetForEditorAsync(quizId, CancellationToken.None);
        quizEditor.Questions.ShouldHaveSingleItem().Id.ShouldBe(qId);

        // Student without active attempt sees empty Questions on GetByIdAsync and gets 403 on GetQuestionsAsync / GetOptionsAsync
        var studentQuizBefore = await studBundle.QuizService.GetByIdAsync(quizId, CancellationToken.None);
        studentQuizBefore.Questions.ShouldBeEmpty();
        (await Should.ThrowAsync<ServiceException>(() => studBundle.QuizService.GetQuestionsAsync(quizId, new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None))).StatusCode.ShouldBe(403);
        (await Should.ThrowAsync<ServiceException>(() => studBundle.QuestionService.GetOptionsAsync(qId, new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None))).StatusCode.ShouldBe(403);

        // TrueFalse question validation (rejects non-TRUE/FALSE text)
        uint tfId = await instBundle.QuestionService.CreateAsync(new CreateQuestionRequestDto("Sky is blue", null, QuestionType.TrueFalse, 5, quizId), CancellationToken.None);
        (await Should.ThrowAsync<ServiceException>(() => instBundle.QuestionService.CreateAnswerOptionAsync(tfId, new CreateAnswerOptionRequestDto("Yes", null, true), CancellationToken.None))).StatusCode.ShouldBe(400);
        await instBundle.QuestionService.CreateAnswerOptionAsync(tfId, new CreateAnswerOptionRequestDto("TRUE", null, true), CancellationToken.None);
        await instBundle.QuestionService.CreateAnswerOptionAsync(tfId, new CreateAnswerOptionRequestDto("FALSE", null, false), CancellationToken.None);

        // Delete unused option works before attempts exist
        uint tempOpt = await instBundle.QuestionService.CreateAnswerOptionAsync(qId, new CreateAnswerOptionRequestDto("Temp", null, false), CancellationToken.None);
        await instBundle.QuestionService.DeleteAnswerOptionAsync(qId, tempOpt, CancellationToken.None);

        // Question update edge cases before attempts: changing SingleChoice -> TrueFalse with incompatible options -> 400; invalid image -> 400; move to another quiz in same course -> OK
        var nonImageFile = await TestDataFactory.AddStoredFileAsync(db, instructor.Id, "doc.pdf", "application/pdf");
        var validImageFile = await TestDataFactory.AddStoredFileAsync(db, instructor.Id, "pic.png", "image/png");
        (await Should.ThrowAsync<ServiceException>(() => instBundle.QuestionService.UpdateAsync(
            qId, new UpdateQuestionRequestDto("2+2=?", null, QuestionType.TrueFalse, 10, quizId), CancellationToken.None))).StatusCode.ShouldBe(400);
        (await Should.ThrowAsync<ServiceException>(() => instBundle.QuestionService.CreateAsync(
            new CreateQuestionRequestDto("BadImg", nonImageFile.Id, QuestionType.SingleChoice, 5, quizId), CancellationToken.None))).StatusCode.ShouldBe(400);

        uint quiz2Id = await instBundle.QuizService.CreateAsync(new CreateQuizRequestDto("Target Quiz", sec.Id, null, null, 50m, false, false), CancellationToken.None);
        uint movableQId = await instBundle.QuestionService.CreateAsync(new CreateQuestionRequestDto("Movable", validImageFile.Id, QuestionType.MultipleChoice, 5, quizId), CancellationToken.None);
        await instBundle.QuestionService.UpdateAsync(movableQId, new UpdateQuestionRequestDto("Moved", validImageFile.Id, QuestionType.MultipleChoice, 5, quiz2Id), CancellationToken.None);
        await instBundle.QuestionService.DeleteAsync(movableQId, CancellationToken.None);
        await instBundle.QuizService.DeleteAsync(quiz2Id, CancellationToken.None);

        // Start a student attempt -> locks quiz/question/option edits & deletes!
        uint attemptId = await studBundle.QuizAttemptService.StartAttemptAsync(new StartAttemptRequestDto(quizId), CancellationToken.None);

        // Student WITH active attempt can now view questions & options (shuffled deterministically)
        var studentQuizActive = await studBundle.QuizService.GetByIdAsync(quizId, CancellationToken.None);
        studentQuizActive.Questions.Length.ShouldBe(2);
        var (activeQuestions, _) = await studBundle.QuizService.GetQuestionsAsync(quizId, new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None);
        activeQuestions.Length.ShouldBe(2);
        var (activeOptions, _) = await studBundle.QuestionService.GetOptionsAsync(qId, new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None);
        activeOptions.Length.ShouldBe(2);

        // Modifications blocked while active attempt exists -> 409
        (await Should.ThrowAsync<ServiceException>(() => instBundle.QuizService.UpdateAsync(
            quizId, new CreateQuizRequestDto("Renamed", sec.Id, 2, 120, 60m, true, true), CancellationToken.None))).StatusCode.ShouldBe(409);
        (await Should.ThrowAsync<ServiceException>(() => instBundle.QuizService.DeleteAsync(quizId, CancellationToken.None))).StatusCode.ShouldBe(409);
        (await Should.ThrowAsync<ServiceException>(() => instBundle.QuestionService.UpdateAsync(
            qId, new UpdateQuestionRequestDto("Changed", null, QuestionType.SingleChoice, 10, quizId), CancellationToken.None))).StatusCode.ShouldBe(409);
        (await Should.ThrowAsync<ServiceException>(() => instBundle.QuestionService.DeleteAsync(qId, CancellationToken.None))).StatusCode.ShouldBe(409);
        (await Should.ThrowAsync<ServiceException>(() => instBundle.QuestionService.DeleteAnswerOptionAsync(qId, opt1Id, CancellationToken.None))).StatusCode.ShouldBe(409);

        // Submit attempt -> now updating PassingThresholdPercent is blocked (409), while title update succeeds!
        string answersJson = JsonSerializer.Serialize(new Dictionary<uint, uint[]> { [qId] = [opt1Id] });
        await studBundle.QuizAttemptService.EndAttemptAsync(new EndAttemptRequestDto(attemptId, answersJson), CancellationToken.None);

        (await Should.ThrowAsync<ServiceException>(() => instBundle.QuizService.UpdateAsync(
            quizId, new CreateQuizRequestDto("Renamed", sec.Id, 2, 120, 75m, true, true), CancellationToken.None))).StatusCode.ShouldBe(409);

        await instBundle.QuizService.UpdateAsync(
            quizId, new CreateQuizRequestDto("Renamed Safely", sec.Id, 2, 120, 60m, true, true), CancellationToken.None);
    }

    [Fact]
    public async Task QuizAttemptService_EnforcesReadinessMaxAttemptsExpiryScoringAndAnswerKeyRedaction()
    {
        await fixture.ResetStateAsync();
        var now = new DateTimeOffset(2026, 10, 7, 14, 0, 0, TimeSpan.Zero);
        var fakeTime = new FakeTimeProvider(now);

        await using var db = fixture.CreateDbContext(fakeTime);
        var instructor = await TestDataFactory.AddUserAsync(db, role: UserRole.Instructor);
        var student = await TestDataFactory.AddUserAsync(db, role: UserRole.Student);
        var course = await TestDataFactory.AddCourseAsync(db, instructors: [instructor]);
        await TestDataFactory.AddEnrollmentAsync(db, student, course, now.UtcDateTime);
        var sec = await TestDataFactory.AddSectionAsync(db, course);

        // Empty quiz -> not ready -> 409
        var emptyQuiz = await TestDataFactory.AddQuizAsync(db, sec, "Empty");
        var studBundle = new UseCaseBundle(fixture, db, student.Id, fakeTime);
        var instBundle = new UseCaseBundle(fixture, db, instructor.Id, fakeTime);

        (await Should.ThrowAsync<ServiceException>(() => studBundle.QuizAttemptService.StartAttemptAsync(new StartAttemptRequestDto(emptyQuiz.Id), CancellationToken.None))).StatusCode.ShouldBe(409);

        // Timed quiz with MaxAttempts = 2
        var quiz = await TestDataFactory.AddQuizAsync(db, sec, "Timed Quiz", passingThresholdPercent: 50m, maxAttempts: 2, timeLimitSeconds: 60, randomizeQuestions: true, randomizeAnswers: true);
        var q1 = await TestDataFactory.AddQuestionWithOptionsAsync(db, quiz, "Q1", QuestionType.SingleChoice, 10);
        uint correctOptId = q1.AnswerOptions.Single(o => o.IsCorrect).Id;

        // Attempt 1: start -> duplicate open attempt blocked (409) -> unsubmitted detail hides IsCorrect
        uint a1Id = await studBundle.QuizAttemptService.StartAttemptAsync(new StartAttemptRequestDto(quiz.Id), CancellationToken.None);
        (await Should.ThrowAsync<ServiceException>(() => studBundle.QuizAttemptService.StartAttemptAsync(new StartAttemptRequestDto(quiz.Id), CancellationToken.None))).StatusCode.ShouldBe(409);

        var openDetail = await studBundle.QuizAttemptService.GetAttemptByAttemptIdAsync(a1Id, CancellationToken.None);
        openDetail.SubmittedAtUtc.ShouldBeNull();
        openDetail.Questions.ShouldHaveSingleItem().Options.All(o => o.IsCorrect is null).ShouldBeTrue();

        // Invalid submission JSON -> 400
        (await Should.ThrowAsync<ServiceException>(() => studBundle.QuizAttemptService.EndAttemptAsync(
            new EndAttemptRequestDto(a1Id, "not-json"), CancellationToken.None))).StatusCode.ShouldBe(400);

        // Valid submission -> 100% pass, reveals answer keys, re-submit -> 409
        string validJson = JsonSerializer.Serialize(new Dictionary<uint, uint[]> { [q1.Id] = [correctOptId] });
        var result1 = await studBundle.QuizAttemptService.EndAttemptAsync(new EndAttemptRequestDto(a1Id, validJson), CancellationToken.None);
        result1.ScorePercent.ShouldBe(100m);
        result1.IsPassed.ShouldBeTrue();
        result1.Questions.ShouldHaveSingleItem().Options.Single(o => o.Id == correctOptId).IsCorrect.ShouldBe(true);

        (await Should.ThrowAsync<ServiceException>(() => studBundle.QuizAttemptService.EndAttemptAsync(
            new EndAttemptRequestDto(a1Id, validJson), CancellationToken.None))).StatusCode.ShouldBe(409);

        // Attempt 2: let it expire past 60s + 5s tolerance -> EndAttemptAsync closes as expired & throws 403
        uint a2Id = await studBundle.QuizAttemptService.StartAttemptAsync(new StartAttemptRequestDto(quiz.Id), CancellationToken.None);
        fakeTime.Advance(TimeSpan.FromSeconds(70));

        (await Should.ThrowAsync<ServiceException>(() => studBundle.QuizAttemptService.EndAttemptAsync(
            new EndAttemptRequestDto(a2Id, validJson), CancellationToken.None))).StatusCode.ShouldBe(403);

        // Student viewing expired attempt with 0 answers CANNOT see answer keys (anti-cheating), while Instructor CAN!
        var expiredStudentView = await studBundle.QuizAttemptService.GetAttemptByAttemptIdAsync(a2Id, CancellationToken.None);
        expiredStudentView.SubmittedAtUtc.ShouldNotBeNull();
        expiredStudentView.ScorePercent.ShouldBe(0m);
        expiredStudentView.Questions.ShouldHaveSingleItem().Options.All(o => o.IsCorrect is null).ShouldBeTrue();

        var expiredInstructorView = await instBundle.QuizAttemptService.GetAttemptByAttemptIdAsync(a2Id, CancellationToken.None);
        expiredInstructorView.Questions.ShouldHaveSingleItem().Options.Single(o => o.Id == correctOptId).IsCorrect.ShouldBe(true);

        // Attempt 3 for Student blocked by MaxAttempts = 2 -> 409
        (await Should.ThrowAsync<ServiceException>(() => studBundle.QuizAttemptService.StartAttemptAsync(new StartAttemptRequestDto(quiz.Id), CancellationToken.None))).StatusCode.ShouldBe(409);

        // Instructor is NOT blocked by MaxAttempts AND instructor attempts do not pollute GetAttemptsAsync (students only)
        uint instAttemptId = await instBundle.QuizAttemptService.StartAttemptAsync(new StartAttemptRequestDto(quiz.Id), CancellationToken.None);
        await instBundle.QuizAttemptService.EndAttemptAsync(new EndAttemptRequestDto(instAttemptId, validJson), CancellationToken.None);

        var (studentAttemptsForManager, _) = await instBundle.QuizAttemptService.GetAttemptsAsync(quiz.Id, new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None);
        studentAttemptsForManager.Length.ShouldBe(2);

        var (myAttempts, _) = await studBundle.QuizAttemptService.GetMyAttemptsAsync(quiz.Id, new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None);
        myAttempts.Length.ShouldBe(2);
    }
}
