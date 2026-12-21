using System.ComponentModel.DataAnnotations;

namespace Krikbuzz.Api.DTOs;

public record SignupRequest(
    [Required, EmailAddress, MaxLength(254)] string Email,
    [Required, MinLength(8), MaxLength(128)] string Password,
    [Required, MaxLength(100)] string Name
);

public record LoginRequest(
    [Required, EmailAddress, MaxLength(254)] string Email,
    [Required, MaxLength(128)] string Password
);

public record UserResponse(
    Guid Id,
    string Name,
    string Email,
    string Role
);

public record AuthResponse(
    string Token,
    UserResponse User
);