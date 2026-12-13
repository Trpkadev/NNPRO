using Backend.Data;
using Backend.Extensions;
using Backend.Models.Entities;

namespace Backend.IntegrationTests.Infrastructure;

public sealed class FixedCurrentUser(uint id) : ICurrentUser {
    public uint Id { get; set; } = id;
}

public static class TestDataFactory {
    public static async Task<User> AddUserAsync(
        AppDbContext db,
        string? username = null,
        string? email = null,
        UserRole role = UserRole.Student,
        string? passwordHash = null)
    {
        string suffix = Guid.NewGuid().ToString("N")[..8];
        var user = new User {
            Username = username ?? $"user_{suffix}",
            Email = email ?? $"user_{suffix}@test.local",
            Role = role,
            PasswordHash = passwordHash ?? "$argon2id$v=19$m=19456,t=2,p=1$AAAAAAAAAAAAAAAAAAAAAA$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    public static async Task<Course> AddCourseAsync(
        AppDbContext db,
        string? title = null,
        string? accessKeyHash = null,
        params User[] instructors)
    {
        string suffix = Guid.NewGuid().ToString("N")[..8];
        var course = new Course {
            Title = title ?? $"Course {suffix}",
            Description = $"Description for {suffix}",
            AccessKey = accessKeyHash
        };

        foreach (var instructor in instructors)
            course.Instructors.Add(instructor);

        db.Courses.Add(course);
        await db.SaveChangesAsync();
        return course;
    }

    public static async Task<Section> AddSectionAsync(AppDbContext db, Course course, string? title = null, ushort order = 1)
    {
        var section = new Section {
            CourseId = course.Id,
            Title = title ?? $"Section {order}",
            Order = order
        };
        db.Sections.Add(section);
        await db.SaveChangesAsync();
        return section;
    }

    public static async Task<Lesson> AddLessonAsync(AppDbContext db, Section section, string? title = null, ushort order = 1)
    {
        var lesson = new Lesson {
            SectionId = section.Id,
            Title = title ?? $"Lesson {order}",
            Content = "Lesson body",
            Order = order
        };
        db.Lessons.Add(lesson);
        await db.SaveChangesAsync();
        return lesson;
    }

    public static async Task<Quiz> AddQuizAsync(
        AppDbContext db,
        Section section,
        string title = "Quiz 1",
        decimal passingThresholdPercent = 50m,
        ushort? maxAttempts = null)
    {
        var quiz = new Quiz {
            SectionId = section.Id,
            Title = title,
            PassingThresholdPercent = passingThresholdPercent,
            MaxAttempts = maxAttempts,
            RandomizeQuestions = false,
            RandomizeAnswers = false
        };
        db.Quizzes.Add(quiz);
        await db.SaveChangesAsync();
        return quiz;
    }

    public static async Task<Question> AddSingleChoiceQuestionAsync(
        AppDbContext db,
        Quiz quiz,
        string text,
        ushort points,
        string correct,
        string wrong)
    {
        var question = new Question {
            QuizId = quiz.Id,
            Text = text,
            Type = QuestionType.SingleChoice,
            Points = points,
            AnswerOptions =
            [
                new AnswerOption { Text = correct, IsCorrect = true },
                new AnswerOption { Text = wrong, IsCorrect = false }
            ]
        };
        db.Questions.Add(question);
        await db.SaveChangesAsync();
        return question;
    }
}
