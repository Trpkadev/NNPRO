using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Backend.Models.Entities;

namespace Backend.Models.DTOs.Request;

public sealed record UpdateUserRoleRequestDto(
    [property: JsonRequired] [EnumDataType(typeof(UserRole))] UserRole Role);