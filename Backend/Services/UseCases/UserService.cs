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
        var (rawCourses, metadata) = await db.Courses.AsNoTracking()
            .Where(course => course.Enrollments.Any(enrollment => enrollment.StudentId == currentUser.Id))
            .Select(course => new {
                course.Id,
                course.Title,
                ShortDescription = course.Description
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

    public async Task<(UserLessonProgressResponseDto[] Progress, Metadata Metadata)> GetMyProgressAsync(RequestQuery request, CancellationToken ct)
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

    public async Task UpdateAsync(uint userId, UpdateUserRequestDto request, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(candidate => candidate.Id == userId, ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        bool duplicateIdentity = await db.Users.AsNoTracking()
            .AnyAsync(candidate => candidate.Id != userId && (candidate.Username == request.Username || candidate.Email == request.Email), ct);
        if (duplicateIdentity)
        {
            logger.UserIdentityConflict(userId, currentUser.Id);
            throw ServiceException.Conflict(Resources.ErrorUserIdentityAlreadyInUse);
        }

        user.Username = request.Username;
        user.Email = request.Email;
        user.PasswordHash = passwordHasher.Hash(request.Password);
        await db.SaveChangesAsync(ct);
        await refreshTokenService.RevokeAllSessionsAsync(userId, authCtx.ClientIp, "User profile updated", ct);

        logger.UserUpdated(currentUser.Id, userId);
    }

    public async Task UpdateAsync(UpdateUserRequestDto request, CancellationToken ct) => await UpdateAsync(currentUser.Id, request, ct);

    public async Task DeleteAsync(uint userId, CancellationToken ct)
    {
        bool userExists = await db.Users.AsNoTracking().AnyAsync(user => user.Id == userId, ct);
        if (!userExists)
            throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        await refreshTokenService.RevokeAllSessionsAsync(userId, authCtx.ClientIp, "User account deleted", ct);
        await db.Users.Where(user => user.Id == userId).ExecuteDeleteAsync(ct);

        logger.UserDeleted(currentUser.Id, userId);
    }

    public async Task DeleteAsync(CancellationToken ct) => await DeleteAsync(currentUser.Id, ct);
}