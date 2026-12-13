using Backend.Exceptions;
using Backend.IntegrationTests.Infrastructure;
using Backend.Models.DTOs.Request;
using Backend.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Backend.IntegrationTests;

[Collection(IntegrationTestCollection.Name)]
public class LearningPathIntegrationTests(IntegrationTestFixture fixture) {
    [Fact]
    public async Task Student_completes_lesson_and_passes_quiz()
    {
        await fixture.ResetStateAsync();
        await using var db = fixture.CreateDbContext();

        var instructor = await TestDataFactory.AddUserAsync(db, role: UserRole.Instructor);
        var student = await TestDataFactory.AddUserAsync(db, role: UserRole.Student);

        var course = await TestDataFactory.AddCourseAsync(db, title: "Path course", instructors: instructor);
        var section = await TestDataFactory.AddSectionAsync(db, course);
        var lesson = await TestDataFactory.AddLessonAsync(db, section);
        var quiz = await TestDataFactory.AddQuizAsync(db, section, passingThresholdPercent: 50m);
        var question = await TestDataFactory.AddSingleChoiceQuestionAsync(
            db, quiz, "2+2?", points: 10, correct: "4", wrong: "5");

        var studentServices = new AppServices(fixture, db, student.Id);

        await studentServices.Enrollments.EnrollIntoCourseAsync(
            new EnrollmentRequestDto(course.Id, null),
            CancellationToken.None);

        await studentServices.Lessons.UpdateProgressAsync(
            lesson.Id,
            new UpdateProgressDto(IsCompleted: true),
            CancellationToken.None);

        var progress = await db.StudentLessonProgresses.SingleAsync(p =>
            p.StudentId == student.Id && p.LessonId == lesson.Id);
        Assert.True(progress.IsCompleted);
        Assert.NotNull(progress.CompletedAtUtc);

        uint attemptId = await studentServices.QuizAttempts.StartAttemptAsync(
            new StartAttemptRequestDto(quiz.Id),
            CancellationToken.None);

        uint correctOptionId = question.AnswerOptions.Single(o => o.IsCorrect).Id;
        var result = await studentServices.QuizAttempts.EndAttemptAsync(
            new EndAttemptRequestDto(attemptId, $$"""{"{{question.Id}}":[{{correctOptionId}}]}"""),
            CancellationToken.None);

        Assert.Equal(100m, result.ScorePercent);
        Assert.True(result.IsPassed);
        Assert.NotNull(result.SubmittedAtUtc);
    }

    [Fact]
    public async Task Quiz_max_attempts_blocks_another_start()
    {
        await fixture.ResetStateAsync();
        await using var db = fixture.CreateDbContext();

        var instructor = await TestDataFactory.AddUserAsync(db, role: UserRole.Instructor);
        var student = await TestDataFactory.AddUserAsync(db, role: UserRole.Student);

        var course = await TestDataFactory.AddCourseAsync(db, instructors: instructor);
        var section = await TestDataFactory.AddSectionAsync(db, course);
        var quiz = await TestDataFactory.AddQuizAsync(db, section, maxAttempts: 1);
        var question = await TestDataFactory.AddSingleChoiceQuestionAsync(
            db, quiz, "Capital of France?", points: 5, correct: "Paris", wrong: "Lyon");

        var studentServices = new AppServices(fixture, db, student.Id);
        await studentServices.Enrollments.EnrollIntoCourseAsync(
            new EnrollmentRequestDto(course.Id, null),
            CancellationToken.None);

        uint attemptId = await studentServices.QuizAttempts.StartAttemptAsync(
            new StartAttemptRequestDto(quiz.Id),
            CancellationToken.None);

        uint wrongOptionId = question.AnswerOptions.Single(o => !o.IsCorrect).Id;
        var first = await studentServices.QuizAttempts.EndAttemptAsync(
            new EndAttemptRequestDto(attemptId, $$"""{"{{question.Id}}":[{{wrongOptionId}}]}"""),
            CancellationToken.None);
        Assert.False(first.IsPassed);

        var blocked = await Assert.ThrowsAsync<ServiceException>(() =>
            studentServices.QuizAttempts.StartAttemptAsync(
                new StartAttemptRequestDto(quiz.Id),
                CancellationToken.None));
        Assert.Equal(409, blocked.StatusCode);
    }
}

