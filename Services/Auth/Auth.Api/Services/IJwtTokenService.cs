using System.Security.Claims;
using Auth.Api.Data;

namespace Auth.Api.Services;

/// <summary>Лаб. 09: видача й перевірка токенів Auth Service.</summary>
public interface IJwtTokenService
{
    /// <summary>Access token (JWT, HS256, 15 хв) з claims sub (userId), unique_name (username), email, role.</summary>
    AccessToken GenerateAccessToken(ApplicationUser user, IEnumerable<string> roles);

    /// <summary>Новий refresh token: криптостійкі 64 байти (значення — клієнту в cookie) + запис для БД (лише хеш, 7 днів).</summary>
    (string Value, RefreshToken Entity) GenerateRefreshToken(string userId, string? ipAddress);

    /// <summary>Перевірка access token тими самими параметрами, що й у сервісах (підпис, issuer, audience, термін).</summary>
    ClaimsPrincipal? ValidateToken(string token);

    /// <summary>SHA-256 хеш значення refresh token (так він зберігається в БД).</summary>
    string HashRefreshToken(string value);
}

public sealed record AccessToken(string Token, DateTime ExpiresAt);
