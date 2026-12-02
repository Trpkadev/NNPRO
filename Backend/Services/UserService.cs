using Backend.Data;
using Backend.Exceptions;
using Backend.Extensions;
using Backend.Logging;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services;

public class UserService(AppDbContext db, ICurrentUser currentUser, IPaginationPolicy paginationPolicy, ILogger<UserService> logger, IRefreshTokenService refreshTokenService, IPasswordHasher passwordHasher) : IUserService {
    public async Task<(UserCourseResponseDto[] Courses, Metadata Metadata)> GetMyCoursesAsync(RequestQuery request, CancellationToken ct)
    {
        var (courses, metadata) = await db.Enrollments.AsNoTracking()
            .Where(enrollment => enrollment.StudentId == currentUser.Id)
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .Select(enrollment => new UserCourseResponseDto(enrollment.Course.Id, enrollment.Course.Title, enrollment.Course.Description))
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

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

        var (users, pagination) = await query
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .Select(user => new UserResponseDto(user.Id, user.Username, user.Email, user.Role.ToString()))
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        return (users, new Metadata(pagination, request));
    }

    public async Task<(UserLessonProgressResponseDto[] Progress, Metadata Metadata)> GetMyProgressAsync(RequestQuery request, CancellationToken ct)
    {
        var (progress, metadata) = await db.StudentLessonProgresses.AsNoTracking()
            .Where(progress => progress.StudentId == currentUser.Id)
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .Select(progress => new UserLessonProgressResponseDto(
                progress.LessonId,
                progress.Lesson.Title,
                progress.Lesson.SectionId,
                progress.Lesson.Section.CourseId,
                progress.IsCompleted,
                progress.CompletedAtUtc))
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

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
        await refreshTokenService.RevokeAllSessionsAsync(userId, null, ct);

        logger.UserUpdated(currentUser.Id, userId);
    }

    public async Task UpdateAsync(UpdateUserRequestDto request, CancellationToken ct) => await UpdateAsync(currentUser.Id, request, ct);

    public async Task DeleteAsync(uint userId, CancellationToken ct)
    {
        bool userExists = await db.Users.AsNoTracking().AnyAsync(user => user.Id == userId, ct);
        if (!userExists)
            throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        await refreshTokenService.RevokeAllSessionsAsync(userId, null, ct);
        await db.Users.Where(user => user.Id == userId).ExecuteDeleteAsync(ct);

        logger.UserDeleted(currentUser.Id, userId);
    }

    public async Task DeleteAsync(CancellationToken ct) => await DeleteAsync(currentUser.Id, ct);
}