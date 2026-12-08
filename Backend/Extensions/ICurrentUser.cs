using System.Security.Claims;
using Backend.Exceptions;

namespace Backend.Extensions;

public interface ICurrentUser {
    uint Id { get; }
}

public static class ClaimsPrincipalExtensions {
    public static uint GetRequiredUserId(this ClaimsPrincipal? principal)
    {
        string? rawId = principal?.FindFirstValue("sub");
        return uint.TryParse(rawId, out uint id) ? id : throw ServiceException.Unauthorized(Resources.ErrorAuthenticatedUserIdentityInvalid);
    }
}

public sealed class CurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser {
    private bool _resolved;

    public uint Id {
        get {
            if (_resolved)
                return field;

            field = httpContextAccessor.HttpContext?.User.GetRequiredUserId() ?? throw ServiceException.Unauthorized(Resources.ErrorAuthenticatedUserIdentityInvalid);
            _resolved = true;
            return field;
        }
    }
}