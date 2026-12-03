using Backend.Services.Collaborators.Interfaces;

namespace Backend.Services.Collaborators;

internal static class TokenBlacklistExtensions {
    public async static Task BlacklistAccessTokensAsync(this ITokenBlacklistService tokenBlacklistService, IEnumerable<(string JwtId, DateTime CreatedAtUtc, DateTime? AccessTokenExpiresAtUtc)> tokens, DateTime nowUtc, TimeSpan fallbackLifetime, CancellationToken ct)
    {
        foreach (var token in tokens.DistinctBy(token => token.JwtId))
        {
            var expiresAtUtc = token.AccessTokenExpiresAtUtc ?? token.CreatedAtUtc.Add(fallbackLifetime);
            var remainingLifetime = expiresAtUtc - nowUtc;
            if (remainingLifetime > TimeSpan.Zero)
                await tokenBlacklistService.BlacklistTokenAsync(token.JwtId, remainingLifetime, ct);
        }
    }
}