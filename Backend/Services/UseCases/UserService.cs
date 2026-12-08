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

public sealed class UserService(AppDbContext db, ICurrentUser currentUser, IPaginationPolicy paginationPolicy, ILogger<UserService> logger, TimeProvider timeProvider, IRefreshTokenService refreshTokenService, IPasswordHasher passwordHasher, IAuthHttpContext authCtx, ICourseAuthorization courseAuthorization) : IUserService {
    public async Task<(UserCourseResponseDto[] Courses, Metadata Metadata)> GetMyCoursesAsync(RequestQuery request, CancellationToken ct)
    {
        var (rawCourses, metadata) = await db.Enrollments.AsNoTracking()
            .Where(enrollment => enrollment.StudentId == currentUser.Id)
            .Select(enrollment => new {
                enrollment.Course.Id,
                enrollment.Course.Title,
                ShortDescription = enrollment.Course.Description,
                CompletedLessons = (uint)db.StudentLessonProgresses.Count(progress =>
                    progress.StudentId == currentUser.Id
                    && progress.IsCompleted
                    && progress.Lesson.Section.CourseId == enrollment.CourseId),
                TotalLessons = (uint)db.Lessons.Count(lesson => lesson.Section.CourseId == enrollment.CourseId),
                ProgressPercent = db.Lessons.Any(lesson => lesson.Section.CourseId == enrollment.CourseId)
                    ? (decimal)db.StudentLessonProgresses.Count(progress => progress.StudentId == currentUser.Id && progress.IsCompleted && progress.Lesson.Section.CourseId == enrollment.CourseId)
                      * 100
                      / db.Lessons.Count(lesson => lesson.Section.CourseId == enrollment.CourseId)
                    : 0m
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        uint[] courseIds = [.. rawCourses.Select(course => course.Id)];

        var instructorsByCourse = courseIds.Length == 0
            ? new Dictionary<uint, CourseInstructorResponseDto[]>()
            : (await db.Courses.AsNoTracking()
                .Where(course => courseIds.Contains(course.Id))
                .Select(course => new {
                    course.Id,
                    Instructors = course.Instructors.OrderBy(instructor => instructor.Id)
                        .Select(instructor => new CourseInstructorResponseDto(instructor.Id, instructor.Username, instructor.Email))
                        .ToArray()
                })
                .ToListAsync(ct))
            .ToDictionary(row => row.Id, row => row.Instructors);

        var nextLessonByCourse = courseIds.Length == 0
            ? new Dictionary<uint, (uint Id, string Title)>()
            : (await db.Lessons.AsNoTracking()
                .Where(lesson => courseIds.Contains(lesson.Section.CourseId)
                                 && !db.StudentLessonProgresses.Any(progress => progress.StudentId == currentUser.Id && progress.IsCompleted && progress.LessonId == lesson.Id))
                .OrderBy(lesson => lesson.Section.Order)
                .ThenBy(lesson => lesson.Section.Id)
                .ThenBy(lesson => lesson.Order)
                .ThenBy(lesson => lesson.Id)
                .Select(lesson => new {
                    lesson.Section.CourseId,
                    lesson.Id,
                    lesson.Title
                })
                .ToListAsync(ct))
            .GroupBy(lesson => lesson.CourseId)
            .ToDictionary(group => group.Key, group => {
                var first = group.First();
                return (first.Id, first.Title);
            });

        UserCourseResponseDto[] courses = [
            .. rawCourses.Select(course => {
                bool hasNext = nextLessonByCourse.TryGetValue(course.Id, out var nextLesson);
                return new UserCourseResponseDto(
                    course.Id,
                    course.Title,
                    course.ShortDescription,
                    instructorsByCourse.GetValueOrDefault(course.Id, []),
                    course.CompletedLessons,
                    course.TotalLessons,
                    Math.Round(course.ProgressPercent, 2),
                    hasNext ? nextLesson.Id : null,
                    hasNext ? nextLesson.Title : null);
            })
        ];
        return (courses, new Metadata(metadata, request));
    }

    public async Task<(UserResponseDto[] Users, Metadata Metadata)> GetUsersAsync(RequestQuery request, CancellationToken ct)
    {
        var role = await db.Users.AsNoTracking()
                       .Where(user => user.Id == currentUser.Id)
                       .Select(user => (UserRole?)user.Role)
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        var query = db.Users.AsNoTracking();

        if (role == UserRole.Instructor)
            query = query.Where(user => user.Role != UserRole.Admin);

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        var (rawUsers, pagination) = await query
            .Select(user => new {
                user.Id,
                user.Username,
                user.Email,
                user.Role,
                EnrollmentCount = user.Enrollments.Count,
                ActiveSessionCount = user.RefreshTokens.Count(token => token.RevokedAtUtc == null && token.ExpiresAtUtc > nowUtc)
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        UserResponseDto[] users = [
            .. rawUsers.Select(user => new UserResponseDto(
                user.Id,
                user.Username,
                user.Email,
                user.Role.ToString(),
                user.EnrollmentCount,
                user.ActiveSessionCount))
        ];
        return (users, new Metadata(pagination, request));
    }

    public async Task<(UserLessonProgressResponseDto[] Progress, Metadata Metadata)> GetMyProgressAsync(uint courseId, RequestQuery request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanAccessAsync(courseId, ct);

        var baseQuery = db.Lessons.AsNoTracking()
            .Where(lesson => lesson.Section.CourseId == courseId)
            .Select(lesson => new {
                LessonId = lesson.Id,
                LessonTitle = lesson.Title,
                lesson.SectionId,
                lesson.Section.CourseId,
                SectionOrder = lesson.Section.Order,
                LessonOrder = lesson.Order,
                IsCompleted = db.StudentLessonProgresses.Where(progress => progress.StudentId == currentUser.Id && progress.LessonId == lesson.Id)
                    .Select(progress => progress.IsCompleted)
                    .FirstOrDefault(),
                CompletedAtUtc = db.StudentLessonProgresses.Where(progress => progress.StudentId == currentUser.Id && progress.LessonId == lesson.Id)
                    .Select(progress => progress.CompletedAtUtc)
                    .FirstOrDefault()
            })
            .Filter(request.Filters);

        var sortedQuery = string.IsNullOrWhiteSpace(request.SortBy)
            ? baseQuery.OrderBy(item => item.SectionOrder)
                .ThenBy(item => item.SectionId)
                .ThenBy(item => item.LessonOrder)
                .ThenBy(item => item.LessonId)
            : baseQuery.OrderByProperty(request.Sorting);

        var (rawProgress, metadata) = await sortedQuery.ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        UserLessonProgressResponseDto[] progress = [
            .. rawProgress.Select(item => new UserLessonProgressResponseDto(
                item.LessonId,
                item.LessonTitle,
                item.SectionId,
                item.CourseId,
                item.IsCompleted,
                item.CompletedAtUtc))
        ];
        return (progress, new Metadata(metadata, request));
    }

    public async Task<(FileResponseDto[] Files, Metadata Metadata)> GetMyFilesAsync(RequestQuery request, CancellationToken ct)
    {
        var (rawFiles, metadata) = await db.StoredFiles.AsNoTracking()
            .Where(file => file.OwnerId == currentUser.Id && file.DeletedAtUtc == null)
            .Select(file => new {
                file.Id,
                file.FileName,
                file.ContentType,
                file.SizeBytes,
                file.CreatedAtUtc,
                file.OwnerId
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        FileResponseDto[] files = [.. rawFiles.Select(file => new FileResponseDto(file.Id, file.FileName, file.ContentType, file.SizeBytes, file.CreatedAtUtc, file.OwnerId))];
        return (files, new Metadata(metadata, request));
    }

    public async Task UpdateAsync(uint userId, UpdateUserRequestDto request, CancellationToken ct)
    {
        var state = await db.Users.AsNoTracking()
                        .Where(candidate => candidate.Id == userId)
                        .Select(candidate => new {
                            UsernameTaken = db.Users.Any(other => other.Id != userId && other.Username == request.Username),
                            EmailTaken = db.Users.Any(other => other.Id != userId && other.Email == request.Email)
                        })
                        .FirstOrDefaultAsync(ct)
                    ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        if (state.UsernameTaken || state.EmailTaken)
        {
            logger.UserIdentityConflict(userId, currentUser.Id);
            throw ServiceException.Conflict(Resources.ErrorUserIdentityAlreadyInUse);
        }

        string passwordHash = passwordHasher.Hash(request.Password);
        var user = db.Users.Local.FirstOrDefault(candidate => candidate.Id == userId);
        if (user is null)
        {
            user = new User {
                Id = userId,
                Username = request.Username,
                Email = request.Email,
                PasswordHash = passwordHash
            };
            var entry = db.Attach(user);
            entry.Property(u => u.Username).IsModified = true;
            entry.Property(u => u.Email).IsModified = true;
            entry.Property(u => u.PasswordHash).IsModified = true;
        }
        else
        {
            user.Username = request.Username;
            user.Email = request.Email;
            user.PasswordHash = passwordHash;
        }

        await db.SaveChangesAsync(ct);
        await refreshTokenService.RevokeAllSessionsAsync(userId, authCtx.ClientIp, "User profile updated", ct);

        logger.UserUpdated(currentUser.Id, userId);
    }

    public Task UpdateAsync(UpdateUserRequestDto request, CancellationToken ct) => UpdateAsync(currentUser.Id, request, ct);

    public async Task DeleteAsync(uint userId, CancellationToken ct)
    {
        if (await db.StoredFiles.IgnoreQueryFilters().AsNoTracking().AnyAsync(file => file.OwnerId == userId, ct))
            throw ServiceException.Conflict(Resources.ErrorCannotDeleteUserWhoOwnsFile);

        if (!await refreshTokenService.RevokeAllSessionsAsync(userId, authCtx.ClientIp, "User account deleted", ct))
            throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        await db.Users.Where(user => user.Id == userId).ExecuteDeleteAsync(ct);

        logger.UserDeleted(currentUser.Id, userId);
    }

    public Task DeleteAsync(CancellationToken ct) => DeleteAsync(currentUser.Id, ct);
}