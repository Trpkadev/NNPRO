namespace Backend.Services.Interfaces;

public enum CourseAuthorizationResult {
    Allowed,
    UserNotFound,
    CourseNotFound,
    Forbidden
}

public interface ICourseAuthorization {
    Task<CourseAuthorizationResult> CheckAccessAsync(uint courseId, CancellationToken ct);

    Task<CourseAuthorizationResult> CheckManageAsync(uint courseId, CancellationToken ct);

    Task EnsureCanAccessAsync(uint courseId, CancellationToken ct);

    Task EnsureCanManageAsync(uint courseId, CancellationToken ct);
}