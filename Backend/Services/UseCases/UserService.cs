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

public class UserService(AppDbContext db, ICurrentUser currentUser, IPaginationPolicy paginationPolicy, ILogger<UserService> logger, IRefreshTokenService refreshTokenService, IPasswordHasher passwordHasher, IAuthHttpContext authCtx) : IUserService {
    public async Task<(UserCourseResponseDto[] Courses, Metadata Metadata)> GetMyCoursesAsync(RequestQuery request, CancellationToken ct)
    {
        var (rawCourses, metadata) = await db.Enrollments.AsNoTracking()
            .Where(enrollment => enrollment.StudentId == currentUser.Id)
            .Select(enrollment => new {
                enrollment.Course.Id,
                enrollment.Course.Title,
                ShortDescription = enrollment.Course.Description
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        UserCourseResponseDto[] courses = [.. rawCourses.Select(course => new UserCourseResponseDto(course.Id, course.Title, course.ShortDescription))];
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

        var (rawUsers, pagination) = await query
            .Select(user => new {
                user.Id,
                user.Username,
                user.Email,
                user.Role
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        UserResponseDto[] users = [.. rawUsers.Select(user => new UserResponseDto(user.Id, user.Username, user.Email, user.Role.ToString()))];
        return (users, new Metadata(pagination, request));
    }

    public async Task<(UserLessonProgressResponseDto[] Progress, Metadata Metadata)> GetMyProgressAsync(uint courseId, RequestQuery request, CancellationToken ct)
    {
        var (rawProgress, metadata) = await db.StudentLessonProgresses.AsNoTracking()
            .Where(progress => progress.StudentId == currentUser.Id)
            .Select(progress => new {
                progress.Id,
                progress.LessonId,
                LessonTitle = progress.Lesson.Title,
                progress.Lesson.SectionId,
                progress.Lesson.Section.CourseId,
                progress.IsCompleted,
                progress.CompletedAtUtc
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        UserLessonProgressResponseDto[] progress = [.. rawProgress.Select(item => new UserLessonProgressResponseDto(item.LessonId, item.LessonTitle, item.SectionId, item.CourseId, item.IsCompleted, item.CompletedAtUtc))];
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