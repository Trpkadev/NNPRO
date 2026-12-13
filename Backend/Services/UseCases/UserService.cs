using System.Data;
using Backend.Configuration;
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
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Backend.Services.UseCases;

public sealed class UserService(AppDbContext db, ICurrentUser currentUser, IPaginationPolicy paginationPolicy, ILogger<UserService> logger, IOptions<JwtOptions> jwtOptions, TimeProvider timeProvider, IRefreshTokenService refreshTokenService, IHasher hasher, IAuthHttpContext authCtx, ICourseAuthorization courseAuthorization) : IUserService {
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
                TotalLessons = (uint)db.Lessons.Count(lesson => lesson.Section.CourseId == enrollment.CourseId)
            })
            .Select(item => new UserCourseRow {
                Id = item.Id,
                Title = item.Title,
                ShortDescription = item.ShortDescription,
                CompletedLessons = item.CompletedLessons,
                TotalLessons = item.TotalLessons,
                ProgressPercent = item.TotalLessons == 0 ? 0m : (decimal)item.CompletedLessons * 100 / item.TotalLessons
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
                        .Select(instructor => new CourseInstructorResponseDto {
                            Id = instructor.Id,
                            Username = instructor.Username,
                            Email = instructor.Email
                        })
                        .ToArray()
                })
                .ToListAsync(ct))
            .ToDictionary(row => row.Id, row => row.Instructors);

        var nextLessonByCourse = courseIds.Length == 0
            ? new Dictionary<uint, (uint Id, string Title)>()
            : (await db.Courses.AsNoTracking()
                .Where(course => courseIds.Contains(course.Id))
                .Select(course => new {
                    course.Id,
                    NextLesson = db.Lessons.Where(lesson => lesson.Section.CourseId == course.Id
                                                            && !db.StudentLessonProgresses.Any(progress => progress.StudentId == currentUser.Id && progress.IsCompleted && progress.LessonId == lesson.Id))
                        .OrderBy(lesson => lesson.Section.Order)
                        .ThenBy(lesson => lesson.Section.Id)
                        .ThenBy(lesson => lesson.Order)
                        .ThenBy(lesson => lesson.Id)
                        .Select(lesson => new { lesson.Id, lesson.Title })
                        .FirstOrDefault()
                })
                .Where(item => item.NextLesson != null)
                .ToListAsync(ct))
            .ToDictionary(item => item.Id, item => (item.NextLesson!.Id, item.NextLesson.Title));

        UserCourseResponseDto[] courses = [
            .. rawCourses.Select(course => {
                bool hasNext = nextLessonByCourse.TryGetValue(course.Id, out var nextLesson);
                return new UserCourseResponseDto {
                    Id = course.Id,
                    Title = course.Title,
                    ShortDescription = course.ShortDescription,
                    Instructors = instructorsByCourse.GetValueOrDefault(course.Id, []),
                    CompletedLessons = course.CompletedLessons,
                    TotalLessons = course.TotalLessons,
                    ProgressPercent = Math.Round(course.ProgressPercent, 2),
                    NextLessonId = hasNext ? nextLesson.Id : null,
                    NextLessonTitle = hasNext ? nextLesson.Title : null
                };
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

        bool isAdmin = role == UserRole.Admin;
        var query = db.Users.AsNoTracking();

        if (!isAdmin)
            query = query.Where(user => user.Role == UserRole.Student && user.Enrollments.Any(enrollment => enrollment.Course.Instructors.Any(instructor => instructor.Id == currentUser.Id)));

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        var (rawUsers, pagination) = await query
            .Select(user => new UserRow {
                Id = user.Id,
                Username = user.Username,
                Email = user.Email,
                Role = user.Role,
                EnrollmentCount = user.Enrollments.Count,
                ActiveSessionCount = isAdmin ? user.RefreshTokens.Count(token => token.RevokedAtUtc == null && token.ExpiresAtUtc > nowUtc) : 0
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        UserResponseDto[] users = [
            .. rawUsers.Select(user => new UserResponseDto {
                Id = user.Id,
                Username = user.Username,
                Email = user.Email,
                Role = user.Role.ToString(),
                EnrollmentCount = user.EnrollmentCount,
                ActiveSessionCount = user.ActiveSessionCount
            })
        ];
        return (users, new Metadata(pagination, request));
    }

    public async Task<(UserLessonProgressResponseDto[] Progress, Metadata Metadata)> GetMyProgressAsync(uint courseId, RequestQuery request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanAccessAsync(courseId, ct);

        var baseQuery = db.Lessons.AsNoTracking()
            .Where(lesson => lesson.Section.CourseId == courseId)
            .Select(lesson => new UserLessonProgressRow {
                LessonId = lesson.Id,
                LessonTitle = lesson.Title,
                SectionId = lesson.SectionId,
                CourseId = lesson.Section.CourseId,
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
            .. rawProgress.Select(item => new UserLessonProgressResponseDto {
                LessonId = item.LessonId,
                LessonTitle = item.LessonTitle,
                SectionId = item.SectionId,
                CourseId = item.CourseId,
                IsCompleted = item.IsCompleted,
                CompletedAtUtc = item.CompletedAtUtc
            })
        ];
        return (progress, new Metadata(metadata, request));
    }

    public async Task<(FileResponseDto[] Files, Metadata Metadata)> GetMyFilesAsync(RequestQuery request, CancellationToken ct)
    {
        var (files, metadata) = await db.StoredFiles.AsNoTracking()
            .Where(file => file.OwnerId == currentUser.Id && file.DeletedAtUtc == null)
            .Select(file => new FileResponseDto {
                Id = file.Id,
                FileName = file.FileName,
                ContentType = file.ContentType,
                SizeBytes = file.SizeBytes,
                CreatedAtUtc = file.CreatedAtUtc,
                OwnerId = file.OwnerId!.Value
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        return (files, new Metadata(metadata, request));
    }

    public Task UpdateAsync(UpdateUserRequestDto request, CancellationToken ct) => UpdateInternalAsync(currentUser.Id, request.Username, request.Email, request.CurrentPassword, request.Password, ct);

    public Task UpdateAsync(uint userId, AdminUpdateUserRequestDto request, CancellationToken ct) => UpdateInternalAsync(userId, request.Username, request.Email, null, request.Password, ct);

    public async Task DeleteAsync(uint userId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var targetUser = await db.Users.FromSqlInterpolated($"SELECT * FROM Users WHERE Id = {userId} FOR UPDATE")
                             .AsNoTracking()
                             .Select(user => new { user.Role })
                             .FirstOrDefaultAsync(ct)
                         ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        if (await db.StoredFiles.AsNoTracking().AnyAsync(file => file.OwnerId == userId && file.DeletedAtUtc == null, ct))
            throw ServiceException.Conflict(Resources.ErrorCannotDeleteUserWhoOwnsFile);

        if (targetUser.Role == UserRole.Admin)
        {
            bool hasAnotherAdmin = await db.Users.AsNoTracking()
                .AnyAsync(user => user.Id != userId && user.Role == UserRole.Admin, ct);
            if (!hasAnotherAdmin)
                throw ServiceException.Conflict(Resources.ErrorLastAdminCannotBeRemoved);
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var accessTokenLifetime = TimeSpan.FromMinutes(jwtOptions.Value.AccessTokenExpirationMinutes);
        var accessTokenCutoffUtc = nowUtc - accessTokenLifetime;

        var activeAccessTokens = await db.RefreshTokens.AsNoTracking()
            .Where(token => token.UserId == userId
                            && (token.AccessTokenExpiresAtUtc > nowUtc
                                || token.AccessTokenExpiresAtUtc == null && token.CreatedAtUtc > accessTokenCutoffUtc))
            .Select(token => new { token.JwtId, token.CreatedAtUtc, token.AccessTokenExpiresAtUtc })
            .ToListAsync(ct);

        int deleted = await db.Users.Where(user => user.Id == userId).ExecuteDeleteAsync(ct);
        if (deleted == 0)
            throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        await transaction.CommitAsync(ct);

        await refreshTokenService.BlacklistAccessTokensAsync(activeAccessTokens.Select(token => (token.JwtId, token.CreatedAtUtc, token.AccessTokenExpiresAtUtc)), ct);

        if (userId == currentUser.Id)
            authCtx.DeleteRefreshTokenCookie();

        logger.UserDeleted(currentUser.Id, userId);
    }

    public Task DeleteAsync(CancellationToken ct) => DeleteAsync(currentUser.Id, ct);

    private async Task UpdateInternalAsync(uint userId, string username, string email, string? currentPassword, string? newPassword, CancellationToken ct)
    {
        var state = await db.Users.AsNoTracking()
                        .Where(candidate => candidate.Id == userId)
                        .Select(candidate => new {
                            candidate.PasswordHash,
                            UsernameTaken = db.Users.Any(other => other.Id != userId && other.Username == username),
                            EmailTaken = db.Users.Any(other => other.Id != userId && other.Email == email)
                        })
                        .FirstOrDefaultAsync(ct)
                    ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        if (currentPassword is not null)
        {
            var currentPasswordCheck = await hasher.VerifyAsync(currentPassword, state.PasswordHash, ct);
            if (currentPasswordCheck == HashCheckResult.Failed)
                throw ServiceException.BadRequest(Resources.ErrorInvalidPassword);
        }

        if (state.UsernameTaken || state.EmailTaken)
        {
            logger.UserIdentityConflict(userId, currentUser.Id);
            throw ServiceException.Conflict(Resources.ErrorUserIdentityAlreadyInUse);
        }

        bool updatePassword = !string.IsNullOrWhiteSpace(newPassword);
        string? passwordHash = updatePassword ? await hasher.HashAsync(newPassword!, ct) : null;

        var user = db.Users.Local.FirstOrDefault(candidate => candidate.Id == userId);
        if (user is null)
        {
            user = new User {
                Id = userId,
                Username = username,
                Email = email,
                PasswordHash = passwordHash ?? state.PasswordHash
            };
            var entry = db.Attach(user);
            entry.Property(u => u.Username).IsModified = true;
            entry.Property(u => u.Email).IsModified = true;
            if (updatePassword)
                entry.Property(u => u.PasswordHash).IsModified = true;
        }
        else
        {
            user.Username = username;
            user.Email = email;
            if (updatePassword)
                user.PasswordHash = passwordHash!;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is MySqlException { Number: 1062 })
        {
            db.ChangeTracker.Clear();
            logger.UserIdentityConflict(userId, currentUser.Id);
            throw ServiceException.Conflict(Resources.ErrorUserIdentityAlreadyInUse);
        }

        await refreshTokenService.RevokeAllSessionsAsync(userId, authCtx.ClientIp, "User profile updated", ct);
        if (userId == currentUser.Id)
            authCtx.DeleteRefreshTokenCookie();

        logger.UserUpdated(currentUser.Id, userId);
    }

    private sealed class UserRow {
        [Filterable] [Sortable] public uint Id { get; init; }
        [Filterable] [Sortable] public string Username { get; init; } = string.Empty;
        [Filterable] [Sortable] public string Email { get; init; } = string.Empty;
        [Filterable] [Sortable] public UserRole Role { get; init; }
        [Filterable] [Sortable] public int EnrollmentCount { get; init; }
        [Filterable] [Sortable] public int ActiveSessionCount { get; init; }
    }

    private sealed class UserCourseRow {
        [Filterable] [Sortable] public uint Id { get; init; }
        [Filterable] [Sortable] public string Title { get; init; } = string.Empty;
        public string ShortDescription { get; init; } = string.Empty;
        [Filterable] [Sortable] public uint CompletedLessons { get; init; }
        [Filterable] [Sortable] public uint TotalLessons { get; init; }
        [Filterable] [Sortable] public decimal ProgressPercent { get; init; }
    }

    private sealed class UserLessonProgressRow {
        [Filterable] [Sortable] public uint LessonId { get; init; }
        [Filterable] [Sortable] public string LessonTitle { get; init; } = string.Empty;
        [Filterable] [Sortable] public uint SectionId { get; init; }
        [Filterable] [Sortable] public uint CourseId { get; init; }
        [Filterable] [Sortable] public ushort SectionOrder { get; init; }
        [Filterable] [Sortable] public ushort LessonOrder { get; init; }
        [Filterable] [Sortable] public bool IsCompleted { get; init; }
        [Filterable] [Sortable] public DateTime? CompletedAtUtc { get; init; }
    }
}