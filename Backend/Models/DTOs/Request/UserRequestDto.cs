using System.ComponentModel.DataAnnotations;

namespace Backend.Models.DTOs.Request;

public sealed record UpdateUserRequestDto(
    [Required] [MinLength(3)] [MaxLength(32)] [RegularExpression(@"^[a-zA-Z0-9._-]+$")] string Username,
    [Required] [EmailAddress] [MaxLength(128)] string Email,
    [Required] [MinLength(8)] [MaxLength(256)] string CurrentPassword,
    [MinLength(8)] [MaxLength(256)] string? Password = null) : IValidatableObject {
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Password is not null && string.IsNullOrWhiteSpace(Password))
            yield return new ValidationResult(Resources.ErrorInvalidPassword, [nameof(Password)]);
    }
}

public sealed record AdminUpdateUserRequestDto(
    [Required] [MinLength(3)] [MaxLength(32)] [RegularExpression(@"^[a-zA-Z0-9._-]+$")] string Username,
    [Required] [EmailAddress] [MaxLength(128)] string Email,
    [MinLength(8)] [MaxLength(256)] string? Password = null) : IValidatableObject {
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Password is not null && string.IsNullOrWhiteSpace(Password))
            yield return new ValidationResult(Resources.ErrorInvalidPassword, [nameof(Password)]);
    }
}