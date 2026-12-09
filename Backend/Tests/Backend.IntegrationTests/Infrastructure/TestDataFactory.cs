using Backend.Data;
using Backend.Extensions;
using Backend.Models.Entities;

namespace Backend.IntegrationTests.Infrastructure;

public sealed class FixedCurrentUser(uint id) : ICurrentUser {
    public uint Id { get; set; } = id;
}

public static class TestDataFactory {
    // Fast valid Argon2id-looking hash not used for real password check unless Argon2PasswordHasher is invoked.
    public const string PlaceholderPasswordHash = "$argon2id$v=19$m=19456,t=2,p=1$AAAAAAAAAAAAAAAAAAAAAA$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";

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
            PasswordHash = passwordHash ?? PlaceholderPasswordHash
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    public static async Task<Course> AddCourseAsync(
        AppDbContext db,
        string? title = null,
        string? description = null,
        string? accessKey = null,
        params User[] instructors)
    {
        string suffix = Guid.NewGuid().ToString("N")[..8];
        var course = new Course {
            Title = title ?? $"Course {suffix}",
            Description = description ?? $"Description for {suffix}",
            AccessKey = accessKey
        };

        foreach (var instructor in instructors)
            course.Instructors.Add(instructor);

        db.Courses.Add(course);
        await db.SaveChangesAsync();
        return course;
    }

    public static async Task<Enrollment> AddEnrollmentAsync(
        AppDbContext db,
        User student,
        Course course,
        DateTime? enrolledAtUtc = null)
    {
        var enrollment = new Enrollment {
            StudentId = student.Id,
            CourseId = course.Id,
            EnrolledAtUtc = enrolledAtUtc ?? DateTime.UtcNow
        };
        db.Enrollments.Add(enrollment);
        await db.SaveChangesAsync();
        return enrollment;
    }

    public static async Task<Section> AddSectionAsync(
        AppDbContext db,
        Course course,
        string? title = null,
        ushort order = 1)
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

    public static async Task<Lesson> AddLessonAsync(
        AppDbContext db,
        Section section,
        string? title = null,
        string? content = null,
        ushort order = 1,
        uint? videoId = null)
    {
        var lesson = new Lesson {
            SectionId = section.Id,
            Title = title ?? $"Lesson {order}",
            Content = content ?? "Lesson content",
            Order = order,
            VideoId = videoId
        };
        db.Lessons.Add(lesson);
        await db.SaveChangesAsync();
        return lesson;
    }

    public static async Task<StoredFile> AddStoredFileAsync(
        AppDbContext db,
        uint? ownerId,
        string fileName = "sample.txt",
        string contentType = "text/plain",
        long sizeBytes = 128,
        string? storagePath = null,
        DateTime? createdAtUtc = null,
        DateTime? deletedAtUtc = null)
    {
        var file = new StoredFile {
            OwnerId = ownerId,
            FileName = fileName,
            ContentType = contentType,
            SizeBytes = sizeBytes,
            StoragePath = storagePath ?? $"{Guid.NewGuid():N}{Path.GetExtension(fileName)}",
            CreatedAtUtc = createdAtUtc ?? deletedAtUtc ?? DateTime.UtcNow,
            DeletedAtUtc = deletedAtUtc
        };
        db.StoredFiles.Add(file);
        await db.SaveChangesAsync();
        return file;
    }

    public static async Task<Quiz> AddQuizAsync(
        AppDbContext db,
        Section section,
        string title = "Quiz 1",
        decimal passingThresholdPercent = 50m,
        ushort? maxAttempts = null,
        uint? timeLimitSeconds = null,
        bool randomizeQuestions = false,
        bool randomizeAnswers = false)
    {
        var quiz = new Quiz {
            SectionId = section.Id,
            Title = title,
            PassingThresholdPercent = passingThresholdPercent,
            MaxAttempts = maxAttempts,
            TimeLimitSeconds = timeLimitSeconds,
            RandomizeQuestions = randomizeQuestions,
            RandomizeAnswers = randomizeAnswers
        };
        db.Quizzes.Add(quiz);
        await db.SaveChangesAsync();
        return quiz;
    }

    public static async Task<Question> AddQuestionWithOptionsAsync(
        AppDbContext db,
        Quiz quiz,
        string text = "Question?",
        QuestionType type = QuestionType.SingleChoice,
        ushort points = 10,
        (string Text, bool IsCorrect)[]? options = null)
    {
        options ??= type switch {
            QuestionType.TrueFalse => [("TRUE", true), ("FALSE", false)],
            QuestionType.MultipleChoice => [("A", true), ("B", true), ("C", false)],
            _ => [("Correct", true), ("Wrong", false)]
        };

        var question = new Question {
            QuizId = quiz.Id,
            Text = text,
            Type = type,
            Points = points,
            AnswerOptions = options.Select(o => new AnswerOption {
                Text = o.Text,
                IsCorrect = o.IsCorrect
            }).ToList()
        };
        db.Questions.Add(question);
        await db.SaveChangesAsync();
        return question;
    }
}
