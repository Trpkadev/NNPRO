using System.Data;
using Backend.Data;
using Backend.Exceptions;
using Backend.Extensions;
using Backend.Logging;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.Collaborators.Interfaces;
using Backend.Services.UseCases.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services.UseCases;

public sealed class CourseService(AppDbContext db, ICurrentUser currentUser, IPaginationPolicy paginationPolicy, IHasher hasher, ILogger<CourseService> logger, ICourseAuthorization courseAuthorization) : ICourseService {
    public async Task<CourseDetailResponseDto> GetByIdAsync(uint id, CancellationToken ct)
    {
        var authorization = await courseAuthorization.CheckAccessAsync(id, ct);
        switch (authorization)
        {
            case CourseAuthorizationResult.UserNotFound:
                throw ServiceException.NotFound(Resources.ErrorUserNotFound);

            case CourseAuthorizationResult.CourseNotFound:
                throw ServiceException.NotFound(Resources.ErrorCourseNotFound);

            case CourseAuthorizationResult.Forbidden:
                throw ServiceException.Forbidden(Resources.ErrorCourseAccessDenied);

            case CourseAuthorizationResult.Allowed:
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(id), id, Resources.ErrorUnexpectedCourseAccessAuthorizationResult);
        }

        var course = await db.Courses.AsNoTracking()
                         .Where(candidate => candidate.Id == id)
                         .Select(candidate => new {
                             candidate.Id,
                             candidate.Title,
                             candidate.Description
                         })
                         .FirstOrDefaultAsync(ct)
                     ?? throw ServiceException.NotFound(Resources.ErrorCourseNotFound);

        var instructors = await db.Users.AsNoTracking()
            .Where(instructor => instructor.TeachingCourses.Any(teachingCourse => teachingCourse.Id == id))
            .OrderBy(instructor => instructor.Id)
            .Select(instructor => new CourseInstructorResponseDto {
                Id = instructor.Id,
                Username = instructor.Username,
                Email = instructor.Email
            })
            .ToArrayAsync(ct);

        var rawSections = await db.Sections.AsNoTracking()
            .Where(section => section.CourseId == id)
            .OrderBy(section => section.Order)
            .ThenBy(section => section.Id)
            .Select(section => new {
                section.Id,
                section.Title,
                section.Order,
                section.CourseId
            })
            .ToListAsync(ct);

        uint[] sectionIds = [.. rawSections.Select(section => section.Id)];
        var lessonsBySection = await LoadLessonSummariesBySectionAsync(sectionIds, ct);
        var quizzesBySection = await LoadQuizSummariesBySectionAsync(sectionIds, ct);

        SectionDetailResponseDto[] sections = [
            .. rawSections.Select(section => {
                var sectionLessons = lessonsBySection.GetValueOrDefault(section.Id, []);
                var sectionQuizzes = quizzesBySection.GetValueOrDefault(section.Id, []);
                uint sectionTotalLessons = (uint)sectionLessons.Length;
                uint sectionCompletedLessons = (uint)sectionLessons.Count(lesson => lesson.IsCompleted);

                return new SectionDetailResponseDto {
                    Id = section.Id,
                    Title = section.Title,
                    Order = section.Order,
                    CourseId = section.CourseId,
                    TotalLessons = sectionTotalLessons,
                    CompletedLessons = sectionCompletedLessons,
                    Lessons = sectionLessons,
                    Quizzes = sectionQuizzes
                };
            })
        ];

        uint totalLessons = (uint)sections.Sum(section => section.TotalLessons);
        uint completedLessons = (uint)sections.Sum(section => section.CompletedLessons);

        return new CourseDetailResponseDto {

            Id = course.Id,
            Title = course.Title,
            Description = course.Description,
            HasAccess = true,
            Instructors = instructors,
            Sections = sections,
            CompletedLessons = completedLessons,
            TotalLessons = totalLessons,
            ProgressPercent = CalculateProgressPercent(completedLessons, totalLessons)
        };
    }

    public async Task<(CourseResponseDto[] Courses, Metadata Metadata)> GetAsync(RequestQuery requestDto, CancellationToken ct)
    {
        var role = await db.Users.AsNoTracking()
                       .Where(user => user.Id == currentUser.Id)
                       .Select(user => (UserRole?)user.Role)
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        bool isAdmin = role == UserRole.Admin;

        var (rawCourses, paginationMetadata) = await db.Courses.AsNoTracking()
            .Select(course => new CourseListRow {
                Id = course.Id,
                Title = course.Title,
                Description = course.Description,
                HasAccess = isAdmin
                            || role == UserRole.Instructor && course.Instructors.Any(instructor => instructor.Id == currentUser.Id)
                            || role == UserRole.Student && course.Enrollments.Any(enrollment => enrollment.StudentId == currentUser.Id),
                EnrolledStudentsCount = course.Enrollments.Count,
                SectionsCount = course.Sections.Count,
                LessonsCount = course.Sections.SelectMany(section => section.Lessons).Count()
            })
            .Filter(requestDto.Filters)
            .OrderByProperty(requestDto.Sorting)
            .ToPagedResultAsync(requestDto, paginationPolicy.MaxUnpagedItems, ct);

        var instructorsByCourse = await LoadInstructorsByCourseAsync([.. rawCourses.Select(course => course.Id)], ct);

        CourseResponseDto[] courses = [
            .. rawCourses.Select(course => new CourseResponseDto {
                Id = course.Id,
                Title = course.Title,
                Description = course.Description,
                HasAccess = course.HasAccess,
                Instructors = instructorsByCourse.GetValueOrDefault(course.Id, []),
                EnrolledStudentsCount = course.EnrolledStudentsCount,
                SectionsCount = course.SectionsCount,
                LessonsCount = course.LessonsCount
            })
        ];
        return (courses, new Metadata(paginationMetadata, requestDto));
    }

    public async Task<(CourseThumbnailResponseDto[] Courses, Metadata Metadata)> GetCourseThumbnailsAsync(CourseThumbnailRequestDto requestDto, CancellationToken ct)
    {
        bool hasMaxLength = requestDto.MaxDescriptionLength is >= 0;
        int maxLength = requestDto.MaxDescriptionLength ?? 0;

        var role = await db.Users.AsNoTracking()
                       .Where(user => user.Id == currentUser.Id)
                       .Select(user => (UserRole?)user.Role)
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        bool isAdmin = role == UserRole.Admin;

        var (rawCourses, paginationMetadata) = await db.Courses.AsNoTracking()
            .Select(course => new {
                course.Id,
                course.Title,
                ShortDescription = hasMaxLength && course.Description.Length > maxLength
#pragma warning disable CA1845
                    ? course.Description.Substring(0, maxLength) + "..."
#pragma warning restore CA1845
                    : course.Description,
                IsEnrolled = db.Enrollments.Any(enrollment => enrollment.StudentId == currentUser.Id && enrollment.CourseId == course.Id),
                IsInstructor = role == UserRole.Instructor && course.Instructors.Any(instructor => instructor.Id == currentUser.Id),
                TotalLessons = (uint)course.Sections.SelectMany(section => section.Lessons).Count(),
                CompletedLessons = (uint)db.StudentLessonProgresses.Count(progress => progress.StudentId == currentUser.Id && progress.IsCompleted && progress.Lesson.Section.CourseId == course.Id),
                NeedsAccessKey = course.AccessKey != null
            })
            .Select(item => new CourseThumbnailRow {
                Id = item.Id,
                Title = item.Title,
                ShortDescription = item.ShortDescription,
                IsEnrolled = item.IsEnrolled,
                HasAccess = isAdmin || item.IsInstructor || item.IsEnrolled,
                TotalLessons = item.TotalLessons,
                CompletedLessons = item.CompletedLessons,
                ProgressPercent = Math.Round(item.TotalLessons == 0 ? 0m : (decimal)item.CompletedLessons * 100 / item.TotalLessons, 2),
                NeedsAccessKey = item.NeedsAccessKey
            })
            .Filter(requestDto.Filters)
            .OrderByProperty(requestDto.Sorting)
            .ToPagedResultAsync(requestDto, paginationPolicy.MaxUnpagedItems, ct);

        var instructorsByCourse = await LoadInstructorsByCourseAsync([.. rawCourses.Select(course => course.Id)], ct);

        CourseThumbnailResponseDto[] thumbnails = [
            .. rawCourses.Select(course => {
                var instructors = instructorsByCourse.GetValueOrDefault(course.Id, []);
                if (!course.HasAccess)
                    instructors = [.. instructors.Select(i => i with { Email = string.Empty })];

                return new CourseThumbnailResponseDto {
                    Id = course.Id,
                    Title = course.Title,
                    ShortDescription = course.ShortDescription,
                    HasAccess = course.HasAccess,
                    IsEnrolled = course.IsEnrolled,
                    Instructors = instructors,
                    TotalLessons = course.TotalLessons,
                    CompletedLessons = course.CompletedLessons,
                    ProgressPercent = course.ProgressPercent,
                    NeedsAccessKey = course.NeedsAccessKey
                };
            })
        ];

        return (thumbnails, new Metadata(paginationMetadata, requestDto));
    }

    public async Task<uint> CreateAsync(CourseCreateRequestDto requestDto, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var creator = await db.Users.FromSqlInterpolated($"SELECT * FROM Users WHERE Id = {currentUser.Id} FOR UPDATE")
                          .FirstOrDefaultAsync(ct)
                      ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        if (creator.Role is not (UserRole.Admin or UserRole.Instructor))
            throw ServiceException.Forbidden(Resources.ErrorCreateCourseForbidden);

        string? accessKey = requestDto.AccessKey is not null ? await hasher.HashAsync(requestDto.AccessKey, ct) : null;

        Course course = new() {
            AccessKey = accessKey,
            Description = requestDto.Description,
            Title = requestDto.Title
        };

        if (creator.Role == UserRole.Instructor)
            course.Instructors.Add(creator);

        db.Courses.Add(course);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        logger.CourseCreated(currentUser.Id, course.Id);
        return course.Id;
    }

    public async Task DeleteAsync(uint id, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageAsync(id, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        if (await db.QuizAttempts.AsNoTracking().AnyAsync(attempt => attempt.Quiz.Section.CourseId == id && attempt.Attempter.Role == UserRole.Student, ct))
            throw ServiceException.Conflict(Resources.ErrorCourseHasQuizAttempts);

        await db.Courses.Where(c => c.Id == id).ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);

        logger.CourseDeleted(currentUser.Id, id);
    }

    public async Task UpdateInstructorsAsync(uint id, CourseUpdateInstructorsRequestDto requestDto, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageAsync(id, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var course = await db.Courses
                         .Include(c => c.Instructors)
                         .FirstOrDefaultAsync(c => c.Id == id, ct)
                     ?? throw ServiceException.NotFound(Resources.ErrorCourseNotFound);

        uint[] distinctInstructorIds = [.. requestDto.InstructorIds.Distinct()];
        var validInstructors = distinctInstructorIds.Length > 0
            ? await db.Users.Where(x => distinctInstructorIds.Contains(x.Id) && (x.Role == UserRole.Instructor || x.Role == UserRole.Admin))
                .ToArrayAsync(ct)
            : [];

        if (validInstructors.Length != distinctInstructorIds.Length)
        {
            logger.InvalidCourseInstructorsUpdate(currentUser.Id, id);
            throw ServiceException.BadRequest(Resources.ErrorUserNotFound);
        }

        course.Instructors.Clear();
        foreach (var instructor in validInstructors)
            course.Instructors.Add(instructor);

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        logger.CourseInstructorsUpdated(currentUser.Id, id, validInstructors.Length);
    }

    public async Task UpdateAsync(uint id, CourseUpdateRequestDto requestDto, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageAsync(id, ct);
        string? accessKey = requestDto.AccessKey is not null ? await hasher.HashAsync(requestDto.AccessKey, ct) : null;
        await db.Courses.Where(c => c.Id == id)
            .ExecuteUpdateAsync(setters => setters
                    .SetProperty(c => c.Title, requestDto.Title)
                    .SetProperty(c => c.Description, requestDto.Description)
                    .SetProperty(c => c.AccessKey, accessKey),
                ct);

        logger.CourseUpdated(currentUser.Id, id);
    }

    public async Task<(CourseResponseDto[] Courses, Metadata Metadata)> GetManageableCoursesAsync(RequestQuery request, CancellationToken ct)
    {
        var role = await db.Users.AsNoTracking()
                       .Where(user => user.Id == currentUser.Id)
                       .Select(user => (UserRole?)user.Role)
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        var query = db.Courses.AsNoTracking();

        if (role != UserRole.Admin)
            query = query.Where(course => course.Instructors.Any(instructor => instructor.Id == currentUser.Id));

        var (rawCourses, metadata) = await query.Select(course => new CourseListRow {
                Id = course.Id,
                Title = course.Title,
                Description = course.Description,
                EnrolledStudentsCount = course.Enrollments.Count,
                SectionsCount = course.Sections.Count,
                LessonsCount = course.Sections.SelectMany(section => section.Lessons).Count()
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        var instructorsByCourse = await LoadInstructorsByCourseAsync([.. rawCourses.Select(course => course.Id)], ct);

        CourseResponseDto[] courses = [
            .. rawCourses.Select(course => new CourseResponseDto {
                Id = course.Id,
                Title = course.Title,
                Description = course.Description,
                HasAccess = true,
                Instructors = instructorsByCourse.GetValueOrDefault(course.Id, []),
                EnrolledStudentsCount = course.EnrolledStudentsCount,
                SectionsCount = course.SectionsCount,
                LessonsCount = course.LessonsCount
            })
        ];
        return (courses, new Metadata(metadata, request));
    }

    public async Task<(CourseInstructorResponseDto[] Instructors, Metadata Metadata)> GetInstructorsAsync(uint id, RequestQuery request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanAccessAsync(id, ct);

        var (instructors, metadata) = await db.Users.AsNoTracking()
            .Where(instructor => instructor.TeachingCourses.Any(course => course.Id == id))
            .Select(instructor => new CourseInstructorResponseDto {
                Id = instructor.Id,
                Username = instructor.Username,
                Email = instructor.Email
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        return (instructors, new Metadata(metadata, request));
    }

    public async Task<(SectionDetailResponseDto[] Sections, Metadata Metadata)> GetSectionsAsync(uint id, RequestQuery request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanAccessAsync(id, ct);

        var (rawSections, metadata) = await db.Sections.AsNoTracking()
            .Where(section => section.CourseId == id)
            .Select(section => new CourseSectionRow {
                Id = section.Id,
                Title = section.Title,
                Order = section.Order,
                CourseId = section.CourseId,
                TotalLessons = (uint)section.Lessons.Count,
                CompletedLessons = (uint)db.StudentLessonProgresses.Count(progress => progress.StudentId == currentUser.Id && progress.IsCompleted && progress.Lesson.SectionId == section.Id)
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        uint[] sectionIds = [.. rawSections.Select(section => section.Id)];
        var lessonsBySection = await LoadLessonSummariesBySectionAsync(sectionIds, ct);
        var quizzesBySection = await LoadQuizSummariesBySectionAsync(sectionIds, ct);

        SectionDetailResponseDto[] sections = [
            .. rawSections.Select(section => new SectionDetailResponseDto {
                Id = section.Id,
                Title = section.Title,
                Order = section.Order,
                CourseId = section.CourseId,
                TotalLessons = section.TotalLessons,
                CompletedLessons = section.CompletedLessons,
                Lessons = lessonsBySection.GetValueOrDefault(section.Id, []),
                Quizzes = quizzesBySection.GetValueOrDefault(section.Id, [])
            })
        ];
        return (sections, new Metadata(metadata, request));
    }

    private async Task<Dictionary<uint, CourseInstructorResponseDto[]>> LoadInstructorsByCourseAsync(uint[] courseIds, CancellationToken ct)
    {
        if (courseIds.Length == 0)
            return [];

        var rows = await db.Courses.AsNoTracking()
            .Where(course => courseIds.Contains(course.Id))
            .Select(course => new {
                course.Id,
                Instructors = course.Instructors.OrderBy(instructor => instructor.Id)
                    .Select(instructor => new CourseInstructorResponseDto {
                        Id = instructor.Id,
                        Username = instructor.Username,
                        Email = instructor.Email
                    })
                    .ToArray()
            })
            .ToListAsync(ct);

        return rows.ToDictionary(row => row.Id, row => row.Instructors);
    }

    private async Task<Dictionary<uint, LessonSummaryResponseDto[]>> LoadLessonSummariesBySectionAsync(uint[] sectionIds, CancellationToken ct)
    {
        if (sectionIds.Length == 0)
            return [];

        var lessons = await db.Lessons.AsNoTracking()
            .Where(lesson => sectionIds.Contains(lesson.SectionId))
            .OrderBy(lesson => lesson.Order)
            .ThenBy(lesson => lesson.Id)
            .Select(lesson => new {
                lesson.Id,
                lesson.Title,
                lesson.Order,
                lesson.SectionId,
                HasVideo = lesson.VideoId != null,
                AttachmentsCount = lesson.Attachments.Count(file => file.DeletedAtUtc == null)
            })
            .ToListAsync(ct);

        if (lessons.Count == 0)
            return [];

        uint[] lessonIds = [.. lessons.Select(lesson => lesson.Id)];
        var progressByLesson = (await db.StudentLessonProgresses.AsNoTracking()
                .Where(progress => progress.StudentId == currentUser.Id && lessonIds.Contains(progress.LessonId))
                .Select(progress => new { progress.LessonId, progress.IsCompleted, progress.CompletedAtUtc })
                .ToListAsync(ct))
            .ToDictionary(progress => progress.LessonId);

        return lessons.Select(lesson => {
                var progress = progressByLesson.GetValueOrDefault(lesson.Id);
                return new LessonSummaryResponseDto {
                    Id = lesson.Id,
                    Title = lesson.Title,
                    Order = lesson.Order,
                    SectionId = lesson.SectionId,
                    HasVideo = lesson.HasVideo,
                    AttachmentsCount = lesson.AttachmentsCount,
                    IsCompleted = progress?.IsCompleted ?? false,
                    CompletedAtUtc = progress?.CompletedAtUtc
                };
            })
            .GroupBy(lesson => lesson.SectionId)
            .ToDictionary(group => group.Key, group => group.ToArray());
    }

    private async Task<Dictionary<uint, QuizSummaryResponseDto[]>> LoadQuizSummariesBySectionAsync(uint[] sectionIds, CancellationToken ct)
    {
        if (sectionIds.Length == 0)
            return [];

        var quizzes = await db.Quizzes.AsNoTracking()
            .Where(quiz => sectionIds.Contains(quiz.SectionId))
            .OrderBy(quiz => quiz.Id)
            .Select(quiz => new {
                quiz.Id,
                quiz.Title,
                quiz.MaxAttempts,
                quiz.TimeLimitSeconds,
                quiz.PassingThresholdPercent,
                quiz.SectionId,
                QuestionsCount = quiz.Questions.Count
            })
            .ToListAsync(ct);

        if (quizzes.Count == 0)
            return [];

        uint[] quizIds = [.. quizzes.Select(quiz => quiz.Id)];
        var attemptsByQuiz = (await db.QuizAttempts.AsNoTracking()
                .Where(attempt => attempt.AttempterId == currentUser.Id && quizIds.Contains(attempt.QuizId))
                .Select(attempt => new { attempt.QuizId, attempt.SubmittedAtUtc, attempt.ScorePercent, attempt.IsPassed })
                .ToListAsync(ct))
            .GroupBy(attempt => attempt.QuizId)
            .ToDictionary(group => group.Key,
                group => new {
                    Count = group.Count(),
                    BestScore = group.Where(a => a.SubmittedAtUtc != null).Select(a => (decimal?)a.ScorePercent).Max(),
                    IsPassed = group.Any(a => a.IsPassed)
                });

        return quizzes.Select(quiz => {
                var stats = attemptsByQuiz.GetValueOrDefault(quiz.Id);
                return new QuizSummaryResponseDto {
                    Id = quiz.Id,
                    Title = quiz.Title,
                    MaxAttempts = quiz.MaxAttempts,
                    TimeLimitSeconds = quiz.TimeLimitSeconds,
                    PassingThresholdPercent = quiz.PassingThresholdPercent,
                    SectionId = quiz.SectionId,
                    QuestionsCount = quiz.QuestionsCount,
                    MyAttemptsCount = stats?.Count ?? 0,
                    BestScorePercent = stats?.BestScore,
                    IsPassed = stats?.IsPassed ?? false
                };
            })
            .GroupBy(quiz => quiz.SectionId)
            .ToDictionary(group => group.Key, group => group.ToArray());
    }

    private static decimal CalculateProgressPercent(uint completedLessons, uint totalLessons) => totalLessons == 0 ? 0m : Math.Round((decimal)completedLessons * 100 / totalLessons, 2);

    private sealed class CourseListRow {
        [Filterable] [Sortable] public uint Id { get; init; }
        [Filterable] [Sortable] public string Title { get; init; } = string.Empty;
        public string Description { get; init; } = string.Empty;
        public bool HasAccess { get; init; }
        [Filterable] [Sortable] public int EnrolledStudentsCount { get; init; }
        [Filterable] [Sortable] public int SectionsCount { get; init; }
        [Filterable] [Sortable] public int LessonsCount { get; init; }
    }

    private sealed class CourseThumbnailRow {
        [Filterable] [Sortable] public uint Id { get; init; }
        [Filterable] [Sortable] public string Title { get; init; } = string.Empty;
        public string ShortDescription { get; init; } = string.Empty;
        public bool IsEnrolled { get; init; }
        public bool HasAccess { get; init; }
        [Filterable] [Sortable] public uint TotalLessons { get; init; }
        [Filterable] [Sortable] public uint CompletedLessons { get; init; }
        [Filterable] [Sortable] public decimal ProgressPercent { get; init; }
        public bool NeedsAccessKey { get; init; }
    }

    private sealed class CourseSectionRow {
        [Filterable] [Sortable] public uint Id { get; init; }
        [Filterable] [Sortable] public string Title { get; init; } = string.Empty;
        [Filterable] [Sortable] public ushort Order { get; init; }
        [Filterable] [Sortable] public uint CourseId { get; init; }
        [Filterable] [Sortable] public uint TotalLessons { get; init; }
        [Filterable] [Sortable] public uint CompletedLessons { get; init; }
    }
}