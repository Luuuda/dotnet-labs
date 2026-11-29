using System.ComponentModel.DataAnnotations;

namespace Auth.Api.Dtos;

public sealed record RegisterRequest
{
    [Required, StringLength(50, MinimumLength = 3), RegularExpression(@"^[a-zA-Z0-9._-]+$", ErrorMessage = "Лише латиниця, цифри, . _ -")]
    public string UserName { get; init; } = "";
    [Required, EmailAddress, StringLength(256)] public string Email { get; init; } = "";
    [Required, StringLength(128, MinimumLength = 8)] public string Password { get; init; } = "";
    [StringLength(200)] public string? FullName { get; init; }
}

public sealed record LoginRequest
{
    /// <summary>Ім'я користувача або email.</summary>
    [Required] public string Login { get; init; } = "";
    [Required] public string Password { get; init; } = "";
}

/// <summary>Відповідь login / refresh: access token у тілі; refresh token — лише в HttpOnly cookie.</summary>
public sealed record AuthResponse(string AccessToken, string TokenType, DateTime ExpiresAt, int ExpiresIn, UserDto User);

/// <summary>Refresh / revoke: токен береться з cookie refresh_token; поле — для клієнтів без cookies (не рекомендовано).</summary>
public sealed record RefreshTokenRequest
{
    public string? RefreshToken { get; init; }
}

public sealed record VerifyEmailRequest
{
    [Required] public string UserId { get; init; } = "";
    /// <summary>Токен з листа (Base64Url).</summary>
    [Required] public string Token { get; init; } = "";
}

public sealed record EmailRequest
{
    [Required, EmailAddress] public string Email { get; init; } = "";
}

public sealed record ResetPasswordRequest
{
    [Required, EmailAddress] public string Email { get; init; } = "";
    [Required] public string Token { get; init; } = "";
    [Required, StringLength(128, MinimumLength = 8)] public string NewPassword { get; init; } = "";
}

public sealed record ChangePasswordRequest
{
    [Required] public string CurrentPassword { get; init; } = "";
    [Required, StringLength(128, MinimumLength = 8)] public string NewPassword { get; init; } = "";
}

public sealed record MessageResponse(string Message);

public sealed record UserDto
{
    public string Id { get; init; } = "";
    public string UserName { get; init; } = "";
    public string? Email { get; init; }
    public bool EmailConfirmed { get; init; }
    public string? FullName { get; init; }
    public string? PhoneNumber { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? LastLoginAt { get; init; }
    public DateTimeOffset? LockoutEnd { get; init; }
    public IReadOnlyList<string> Roles { get; init; } = [];
}

public sealed record UpdateUserRequest
{
    [StringLength(200)] public string? FullName { get; init; }
    [Phone, StringLength(20)] public string? PhoneNumber { get; init; }
}

public sealed record AssignRoleRequest
{
    [Required] public string Role { get; init; } = "";
}

public sealed record RefreshTokenDto(Guid Id, DateTime CreatedAt, string? CreatedByIp, DateTime ExpiresAt, DateTime? RevokedAt,
    string? RevokedByIp, string? RevokedReason, bool Replaced, bool IsActive);

public sealed record PagedUsers(IReadOnlyList<UserDto> Items, int Page, int PageSize, int TotalCount);
