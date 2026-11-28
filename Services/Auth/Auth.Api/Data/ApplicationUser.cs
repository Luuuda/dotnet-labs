using Microsoft.AspNetCore.Identity;

namespace Auth.Api.Data;

/// <summary>Користувач платформи (розширює IdentityUser: Id, UserName, Email, EmailConfirmed, PasswordHash, Lockout…).</summary>
public sealed class ApplicationUser : IdentityUser
{
    /// <summary>Ім'я для відображення (профіль, PUT /users/{id}).</summary>
    public string? FullName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAt { get; set; }

    public List<RefreshToken> RefreshTokens { get; set; } = [];
}
