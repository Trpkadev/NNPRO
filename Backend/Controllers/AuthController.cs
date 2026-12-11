using Backend.Logging;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Services.Collaborators.Interfaces;
using Backend.Services.UseCases.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using static Backend.Services.UseCases.Interfaces.IRefreshTokenService;

namespace Backend.Controllers;

[Route("api/auth")]
[Tags("Authentication")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public class AuthController(IAuthService authService, IRefreshTokenService refreshTokenService, IAuthHttpContext authHttpContext, ILogger<AuthController> logger) : ApiControllerBase {
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthPolicy")]
    [EndpointSummary("User login")]
    [EndpointDescription("Authenticates using a username or email and password. Returns an access token and sets the HttpOnly refreshToken cookie. If an Origin header is sent, it must be allowed.")]
    [ProducesResponseType<Wrapper<AuthResponseDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AuthResponseDto>> Login([FromBody] LoginRequestDto requestDto, CancellationToken ct)
    {
        logger.EndpointInvoked(nameof(Login), 0, HttpContext.TraceIdentifier);
        if (!authHttpContext.IsAllowedOrigin())
        {
            logger.OriginRejected(nameof(Login), HttpContext.TraceIdentifier);
            return Forbid();
        }

        var currentSession = authHttpContext.CurrentSession;
        var response = await authService.LoginAsync(requestDto, authHttpContext.ClientIp, authHttpContext.UserAgent, currentSession.UserId, currentSession.JwtId, ct);
        if (response is null)
            return Unauthorized();

        if (string.IsNullOrWhiteSpace(currentSession.JwtId) && authHttpContext.RefreshToken is {} oldRefreshToken)
            await refreshTokenService.RevokeByRefreshTokenAsync(oldRefreshToken, authHttpContext.ClientIp, ct);

        authHttpContext.SetRefreshTokenCookie(response.RefreshToken);
        return Ok(response);
    }

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthPolicy")]
    [EndpointSummary("Register a new user account")]
    [EndpointDescription("Creates an account, returns an access token and sets the HttpOnly refreshToken cookie. If an Origin header is sent, it must be allowed.")]
    [ProducesResponseType<Wrapper<AuthResponseDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AuthResponseDto>> Register([FromBody] RegisterRequestDto registerRequest, CancellationToken ct)
    {
        logger.EndpointInvoked(nameof(Register), 0, HttpContext.TraceIdentifier);
        if (!authHttpContext.IsAllowedOrigin())
        {
            logger.OriginRejected(nameof(Register), HttpContext.TraceIdentifier);
            return Forbid();
        }

        var response = await authService.RegisterAsync(registerRequest, authHttpContext.ClientIp, authHttpContext.UserAgent, ct);
        if (response is null)
            return Conflict();

        authHttpContext.SetRefreshTokenCookie(response.RefreshToken);
        return Ok(response);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthPolicy")]
    [EndpointSummary("Refresh authentication access token")]
    [EndpointDescription("Requires the HttpOnly refreshToken cookie and an allowed Origin header. Issues a new access token and rotates the cookie.")]
    [ProducesResponseType<Wrapper<AuthResponseDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponseDto>> RefreshToken(CancellationToken ct)
    {
        logger.EndpointInvoked(nameof(RefreshToken), 0, HttpContext.TraceIdentifier);
        if (!authHttpContext.IsAllowedOrigin(requireOrigin: true))
        {
            logger.OriginRejected(nameof(RefreshToken), HttpContext.TraceIdentifier);
            return Forbid();
        }

        if (authHttpContext.RefreshToken is not {} refreshToken)
        {
            if (authHttpContext.HasRefreshTokenCookie)
                authHttpContext.DeleteRefreshTokenCookie();

            return Unauthorized();
        }

        var refreshTokenRequest = new RefreshTokenRequestDto(refreshToken);
        var result = await refreshTokenService.RefreshAsync(refreshTokenRequest, authHttpContext.ClientIp, ct);
        switch (result.Status)
        {
            case RefreshTokenStatus.Success when result.Response is not null:
                authHttpContext.SetRefreshTokenCookie(result.Response.RefreshToken);
                return Ok(result.Response);

            case RefreshTokenStatus.ConcurrentRotation:
                return Unauthorized();

            case RefreshTokenStatus.InvalidOrExpired:
            default:
                authHttpContext.DeleteRefreshTokenCookie();
                return Unauthorized();
        }
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthPolicy")]
    [EndpointSummary("Logout user and revoke refresh token")]
    [EndpointDescription("Revokes the session using the refreshToken cookie, or the bearer token if the cookie is unavailable, then expires the cookie. A valid access token is not required.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> Logout(CancellationToken ct)
    {
        logger.EndpointInvoked(nameof(Logout), 0, HttpContext.TraceIdentifier);
        bool hasRefreshCookie = authHttpContext.HasRefreshTokenCookie;
        if (!authHttpContext.IsAllowedOrigin(requireOrigin: hasRefreshCookie))
        {
            logger.OriginRejected(nameof(Logout), HttpContext.TraceIdentifier);
            return Forbid();
        }

        bool revoked = false;
        if (authHttpContext.RefreshToken is {} refreshToken)
            revoked = await refreshTokenService.RevokeByRefreshTokenAsync(refreshToken, authHttpContext.ClientIp, ct);

        if (!revoked)
        {
            var currentSession = authHttpContext.CurrentSession;
            if (currentSession.UserId.HasValue && !string.IsNullOrEmpty(currentSession.JwtId))
                await refreshTokenService.RevokeCurrentSessionAsync(currentSession.UserId.Value, currentSession.JwtId, authHttpContext.ClientIp, ct);
        }

        authHttpContext.DeleteRefreshTokenCookie();
        return NoContent();
    }
}