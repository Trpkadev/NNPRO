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

public class CourseService(AppDbContext db, ICurrentUser currentUser, IPaginationPolicy paginationPolicy, ILogger<CourseService> logger, ICourseAuthorization courseAuthorization) : ICourseService {
    public async Task<CourseResponseDto> GetByIdAsync(uint id, CancellationToken ct)
    {
        var course = await db.Courses.AsNoTracking()
            .Join(db.Users.AsNoTracking(), course => currentUser.Id, user => user.Id, (course, user) => new {
                Course = course,
                user.Role
            })
            .Where(result => result.Course.Id == id)
            .Select(result => new CourseResponseDto(result.Course.Id, result.Course.Title, result.Course.Description,
                result.Role == UserRole.Admin
                || result.Role == UserRole.Instructor && result.Course.Instructors.Any(instructor => instructor.Id == currentUser.Id)
                || result.Role == UserRole.Student && db.Enrollments.Any(enrollment => enrollment.CourseId == result.Course.Id && enrollment.StudentId == currentUser.Id)))
            .FirstOrDefaultAsync(ct);

        if (course is not null)
            return course;

        var authorization = await courseAuthorization.CheckAccessAsync(id, ct);
        if (authorization == CourseAuthorizationResult.UserNotFound)
            throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        throw ServiceException.NotFound(Resources.ErrorCourseNotFound);
    }

    public async Task<(CourseResponseDto[] Courses, Metadata Metadata)> GetAsync(RequestQuery requestDto, CancellationToken ct)
    {
        var (rawCourses, paginationMetadata) = await db.Courses.AsNoTracking()
            .Select(course => new {
                course.Id,
                course.Title,
                course.Description,
                HasAccess = true
            })
            .Filter(requestDto.Filters)
            .OrderByProperty(requestDto.Sorting)
            .ToPagedResultAsync(requestDto, paginationPolicy.MaxUnpagedItems, ct);

        CourseResponseDto[] courses = [.. rawCourses.Select(course => new CourseResponseDto(course.Id, course.Title, course.Description, course.HasAccess))];
        return (courses, new Metadata(paginationMetadata, requestDto));
    }

    public async Task<(CourseThumbnailResponseDto[] Courses, Metadata Metadata)> GetCourseThumbnailsAsync(CourseThumbnailRequestDto requestDto, CancellationToken ct)
    {
        bool hasMaxLength = requestDto.MaxDescriptionLength is >= 0;
        int maxLength = requestDto.MaxDescriptionLength ?? 0;

        var (rawCourses, paginationMetadata) = await db.Courses.AsNoTracking()
            .Select(course => new {
                course.Id,
                course.Title,
                ShortDescription = hasMaxLength && course.Description.Length > maxLength
 #pragma warning disable CA1845
                    ? course.Description.Substring(0, maxLength) + "..."
 #pragma warning restore CA1845
                    : course.Description,
                HasAccess = db.Enrollments.AsNoTracking()
                    .Any(enrollment => enrollment.StudentId == currentUser.Id && enrollment.CourseId == course.Id)
            })
            .Filter(requestDto.Filters)
            .OrderByProperty(requestDto.Sorting)
            .ToPagedResultAsync(requestDto, paginationPolicy.MaxUnpagedItems, ct);

        CourseThumbnailResponseDto[] thumbnails = [.. rawCourses.Select(course => new CourseThumbnailResponseDto(course.Id, course.Title, course.ShortDescription, course.HasAccess))];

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
            ? await db.Users.Where(x => distinctInstructorIds.AsEnumerable().Contains(x.Id) && (x.Role == UserRole.Instructor || x.Role == UserRole.Admin))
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

        var (rawCourses, metadata) = await query.Select(course => new {
                course.Id,
                course.Title,
                course.Description,
                HasAccess = true
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        CourseResponseDto[] courses = [.. rawCourses.Select(course => new CourseResponseDto(course.Id, course.Title, course.Description, course.HasAccess))];
        return (courses, new Metadata(metadata, request));
    }

    public async Task<(CourseInstructorResponseDto[] Instructors, Metadata Metadata)> GetInstructorsAsync(uint id, RequestQuery request, CancellationToken ct)
    {
        var (rawInstructors, metadata) = await db.Users.AsNoTracking()
            .Where(instructor => instructor.TeachingCourses.Any(course => course.Id == id))
            .Select(instructor => new {
                instructor.Id,
                instructor.Username
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        if (metadata.TotalItems == 0 && !await db.Courses.AsNoTracking().AnyAsync(course => course.Id == id, ct))
            throw ServiceException.NotFound(Resources.ErrorCourseNotFound);

        CourseInstructorResponseDto[] instructors = [.. rawInstructors.Select(instructor => new CourseInstructorResponseDto(instructor.Id, instructor.Username))];
        return (instructors, new Metadata(metadata, request));
    }

    public async Task<(SectionResponseDto[] Sections, Metadata Metadata)> GetSectionsAsync(uint id, RequestQuery request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanAccessAsync(id, ct);

        var (rawSections, metadata) = await db.Sections.AsNoTracking()
            .Where(section => section.CourseId == id)
            .Select(section => new {
                section.Id,
                section.Title,
                section.Order,
                section.CourseId
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        SectionResponseDto[] sections = [.. rawSections.Select(section => new SectionResponseDto(section.Id, section.Title, section.Order, section.CourseId))];
        return (sections, new Metadata(metadata, request));
    }
}