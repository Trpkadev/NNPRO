using System.ComponentModel.DataAnnotations;

namespace Backend.Models.Entities;

public class RefreshToken : IValidatableObject {
    public uint Id { get; set; }

    [Required]
    [MaxLength(64)]
    public required string TokenHash { get; set; }

    [Required]
    [MaxLength(32)]
    public required string JwtId { get; set; }

    public Guid TokenFamilyId { get; set; }

    [Range(1, uint.MaxValue)]
    public uint UserId { get; set; }

    public User User { get; set; } = null!;

    public required DateTime ExpiresAtUtc { get; set; }
    public DateTime? AccessTokenExpiresAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }

    [MaxLength(45)]
    public string? CreatedByIp { get; set; }

    [MaxLength(512)]
    public string? UserAgent { get; set; }

    [MaxLength(100)]
    public string? DeviceName { get; set; }

    public DateTime? RevokedAtUtc { get; set; }

    [MaxLength(45)]
    public string? RevokedByIp { get; set; }

    [MaxLength(128)]
    public string? ReasonRevoked { get; set; }

    [MaxLength(64)]
    public string? ReplacedByTokenHash { get; set; }

    public bool IsRevoked => RevokedAtUtc.HasValue;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (TokenFamilyId == Guid.Empty)
            yield return new ValidationResult(Resources.ValidationRefreshTokenFamilyIdRequired, [nameof(TokenFamilyId)]);

        if (CreatedAtUtc == default)
            yield return new ValidationResult(Resources.ValidationRefreshTokenCreatedAtRequired, [nameof(CreatedAtUtc)]);

        if (ExpiresAtUtc == default)
            yield return new ValidationResult(Resources.ValidationRefreshTokenExpiresAtRequired, [nameof(ExpiresAtUtc)]);

        if (CreatedAtUtc != default && ExpiresAtUtc != default && ExpiresAtUtc <= CreatedAtUtc)
            yield return new ValidationResult(Resources.ValidationRefreshTokenExpiresBeforeCreated, [nameof(CreatedAtUtc), nameof(ExpiresAtUtc)]);

        if (AccessTokenExpiresAtUtc.HasValue && CreatedAtUtc != default && AccessTokenExpiresAtUtc.Value <= CreatedAtUtc)
            yield return new ValidationResult(Resources.ValidationRefreshTokenAccessTokenExpiresBeforeCreated, [nameof(CreatedAtUtc), nameof(AccessTokenExpiresAtUtc)]);

        if (RevokedAtUtc.HasValue && CreatedAtUtc != default && RevokedAtUtc.Value < CreatedAtUtc)
            yield return new ValidationResult(Resources.ValidationRefreshTokenRevokedBeforeCreated, [nameof(CreatedAtUtc), nameof(RevokedAtUtc)]);

        if (ReplacedByTokenHash is null)
            yield break;

        if (string.IsNullOrWhiteSpace(ReplacedByTokenHash))
            yield return new ValidationResult(Resources.ValidationRefreshTokenReplacedByHashInvalid, [nameof(ReplacedByTokenHash)]);

        if (string.Equals(ReplacedByTokenHash, TokenHash, StringComparison.OrdinalIgnoreCase))
            yield return new ValidationResult(Resources.ValidationRefreshTokenReplacedBySelf, [nameof(TokenHash), nameof(ReplacedByTokenHash)]);

        if (!RevokedAtUtc.HasValue)
            yield return new ValidationResult(Resources.ValidationRefreshTokenReplacedMustBeRevoked, [nameof(RevokedAtUtc), nameof(ReplacedByTokenHash)]);
    }
}