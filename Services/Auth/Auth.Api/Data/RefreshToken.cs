namespace Auth.Api.Data;

/// <summary>
/// Refresh token у власній таблиці RefreshTokens: дати створення, закінчення (7 днів) і відкликання, ланцюжок ротації.
/// У БД зберігається лише SHA-256 хеш токена — витік таблиці не дає робочих токенів.
/// </summary>
public sealed class RefreshToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserId { get; set; } = "";
    public ApplicationUser? User { get; set; }
    /// <summary>SHA-256 (Base64) від значення токена, яке отримав клієнт у cookie.</summary>
    public string TokenHash { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string? CreatedByIp { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? RevokedByIp { get; set; }
    public string? RevokedReason { get; set; }
    /// <summary>Хеш токена, яким цей замінено під час rotation (ланцюжок для виявлення повторного використання).</summary>
    public string? ReplacedByTokenHash { get; set; }

    public bool IsExpired => DateTime.UtcNow >= ExpiresAt;
    public bool IsRevoked => RevokedAt is not null;
    public bool IsActive => !IsRevoked && !IsExpired;
}
