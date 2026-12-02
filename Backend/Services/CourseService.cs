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

public class CourseService(AppDbContext db, ICurrentUser currentUser, IPaginationPolicy paginationPolicy, ILogger<CourseService> logger, ICourseAuthorization courseAuthorization) : ICourseService {
    public async Task<CourseResponseDto> GetByIdAsync(uint id, CancellationToken ct)
    {
        var access = await courseAuthorization.CheckAccessAsync(id, ct);
        switch (access)
        {
            case CourseAuthorizationResult.CourseNotFound:
                throw ServiceException.NotFound(Resources.ErrorCourseNotFound);

            case CourseAuthorizationResult.UserNotFound:
                throw ServiceException.NotFound(Resources.ErrorUserNotFound);

            case CourseAuthorizationResult.Allowed:
            case CourseAuthorizationResult.Forbidden:
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(id), id, Resources.ErrorUnexpectedCourseAccessAuthorizationResult);
        }

        bool hasAccess = access == CourseAuthorizationResult.Allowed;
        var course = await db.Courses.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new CourseResponseDto(x.Id, x.Title, x.Description, hasAccess))
            .FirstOrDefaultAsync(ct);

        return course ?? throw ServiceException.NotFound(Resources.ErrorCourseNotFound);
    }

    public async Task<(CourseResponseDto[] Courses, Metadata Metadata)> GetAsync(RequestQuery requestDto, CancellationToken ct)
    {
        var (courses, paginationMetadata) = await db.Courses.AsNoTracking()
            .Filter(requestDto.Filters)
            .OrderByProperty(requestDto.Sorting)
            .Select(x => new CourseResponseDto(x.Id, x.Title, x.Description, true))
            .ToPagedResultAsync(requestDto, paginationPolicy.MaxUnpagedItems, ct);

        return (courses, new Metadata(paginationMetadata, requestDto));
    }

    public async Task<(CourseThumbnailResponseDto[] Courses, Metadata Metadata)> GetCourseThumbnailsAsync(CourseThumbnailRequestDto requestDto, CancellationToken ct)
    {
        var (rawCourses, paginationMetadata) = await db.Courses.AsNoTracking()
            .Filter(requestDto.Filters)
            .OrderByProperty(requestDto.Sorting)
            .Select(x => new { x.Id, x.Title, x.Description })
            .ToPagedResultAsync(requestDto, paginationPolicy.MaxUnpagedItems, ct);

        uint[] pageCourseIds = [.. rawCourses.Select(x => x.Id)];

        var enrolledCourseIds = pageCourseIds.Length > 0
            ? (await db.Enrollments.AsNoTracking()
                .Where(x => x.StudentId == currentUser.Id && pageCourseIds.AsEnumerable().Contains(x.CourseId))
                .Select(x => x.CourseId)
                .ToListAsync(ct))
            .ToHashSet()
            : [];

        bool hasMaxLength = requestDto.MaxDescriptionLength is >= 0;
        int maxLength = requestDto.MaxDescriptionLength ?? 0;

        var thumbnails = rawCourses.Select(x => new CourseThumbnailResponseDto(
            x.Id,
            x.Title,
            hasMaxLength && x.Description.Length > maxLength ? string.Concat(x.Description.AsSpan(0, maxLength), "...") : x.Description,
            enrolledCourseIds.Contains(x.Id)
        )).ToArray();

        return (thumbnails, new Metadata(paginationMetadata, requestDto));
    }

    public async Task<uint> CreateAsync(CourseCreateRequestDto requestDto, CancellationToken ct)
    {
        var role = await db.Users.AsNoTracking()
                       .Where(candidate => candidate.Id == currentUser.Id)
                       .Select(candidate => (UserRole?)candidate.Role)
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        if (role is not (UserRole.Admin or UserRole.Instructor))
            throw ServiceException.Forbidden(Resources.ErrorCreateCourseForbidden);

        Course course = new() {
            AccessKey = requestDto.AccessKey,
            Description = requestDto.Description,
            Title = requestDto.Title
        };

        if (role == UserRole.Instructor)
        {
            var instructor = db.Users.Local.FirstOrDefault(u => u.Id == currentUser.Id);
            if (instructor is null)
            {
                instructor = new User { Id = currentUser.Id };
                db.Attach(instructor);
            }

            course.Instructors.Add(instructor);
        }

        db.Courses.Add(course);
        await db.SaveChangesAsync(ct);

        logger.CourseCreated(currentUser.Id, course.Id);
        return course.Id;
    }

    public async Task RemoveAsync(uint id, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageAsync(id, ct);
        await db.Courses.Where(c => c.Id == id).ExecuteDeleteAsync(ct);

        logger.CourseDeleted(currentUser.Id, id);
    }

    public async Task UpdateInstructorsAsync(uint id, CourseUpdateInstructorsRequestDto requestDto, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageAsync(id, ct);

        var course = await db.Courses
                         .Include(c => c.Instructors)
                         .FirstOrDefaultAsync(c => c.Id == id, ct)
                     ?? throw ServiceException.NotFound(Resources.ErrorCourseNotFound);

        uint[] distinctInstructorIds = [.. requestDto.InstructorIds.Distinct()];
        var instructors = distinctInstructorIds.Length > 0
            ? await db.Users
                .Where(x => distinctInstructorIds.AsEnumerable().Contains(x.Id) && (x.Role == UserRole.Instructor || x.Role == UserRole.Admin))
                .ToListAsync(ct)
            : [];

        if (instructors.Count != distinctInstructorIds.Length)
        {
            logger.InvalidCourseInstructorsUpdate(currentUser.Id, id);
            throw ServiceException.BadRequest(Resources.ErrorUserNotFound);
        }

        course.Instructors.Clear();
        foreach (var instructor in instructors)
            course.Instructors.Add(instructor);

        await db.SaveChangesAsync(ct);
        logger.CourseInstructorsUpdated(currentUser.Id, id, instructors.Count);
    }

    public async Task UpdateAsync(uint id, CourseUpdateRequestDto requestDto, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageAsync(id, ct);
        await db.Courses.Where(c => c.Id == id)
            .ExecuteUpdateAsync(setters => setters
                    .SetProperty(c => c.Title, requestDto.Title)
                    .SetProperty(c => c.Description, requestDto.Description)
                    .SetProperty(c => c.AccessKey, requestDto.AccessKey),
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

        var (courses, metadata) = await query.Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .Select(course => new CourseResponseDto(course.Id, course.Title, course.Description, true))
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        return (courses, new Metadata(metadata, request));
    }

    public async Task<(CourseInstructorResponseDto[] Instructors, Metadata Metadata)> GetInstructorsAsync(uint id, RequestQuery request, CancellationToken ct)
    {
        if (!await db.Courses.AsNoTracking().AnyAsync(course => course.Id == id, ct))
            throw ServiceException.NotFound(Resources.ErrorCourseNotFound);

        var (instructors, metadata) = await db.Courses.AsNoTracking()
            .Where(course => course.Id == id)
            .SelectMany(course => course.Instructors.OrderBy(instructor => instructor.Id)
                .Select(instructor => new CourseInstructorResponseDto(instructor.Id, instructor.Username)))
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        return (instructors, new Metadata(metadata, request));
    }

    public async Task<(SectionResponseDto[] Sections, Metadata Metadata)> GetSectionsAsync(uint id, RequestQuery request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanAccessAsync(id, ct);

        var (sections, metadata) = await db.Sections.AsNoTracking()
            .Where(section => section.CourseId == id)
            .OrderBy(section => section.Order)
            .ThenBy(section => section.Id)
            .Select(section => new SectionResponseDto(section.Id, section.Title, section.Order, section.CourseId))
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        return (sections, new Metadata(metadata, request));
    }
}