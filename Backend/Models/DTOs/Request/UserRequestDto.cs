using System.ComponentModel.DataAnnotations;
using Backend.Models.Entities;

namespace Backend.Models.DTOs.Request;

public sealed record CreateUserRequestDto(
    [Required] [MinLength(3)] [MaxLength(32)] [RegularExpression(@"^[a-zA-Z0-9._-]+$")] string Username,
    [Required] [EmailAddress] [MaxLength(128)] string Email,
    [Required] [MinLength(8)] [MaxLength(256)] string Password,
    [Required] [EnumDataType(typeof(UserRole))] UserRole Role);

public sealed record UpdateUserRequestDto(
    [Required] [MinLength(3)] [MaxLength(32)] [RegularExpression(@"^[a-zA-Z0-9._-]+$")] string Username,
    [Required] [EmailAddress] [MaxLength(128)] string Email,
    [Required] [MinLength(8)] [MaxLength(256)] string Password);