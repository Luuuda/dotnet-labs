namespace Auth.Api.Options;

/// <summary>
/// Налаштування JWT (секція «Jwt»). Ті самі Issuer / Audience / SecretKey отримують усі сервіси платформи (AppHost),
/// тож вони перевіряють access token локально, не звертаючись до Auth Service.
/// </summary>
public sealed class JwtSettings
{
    public const string Section = "Jwt";
    public string Issuer { get; set; } = "cinema-auth-service";
    public string Audience { get; set; } = "cinema-platform";
    /// <summary>Секрет HS256 (≥ 32 байти). В AppHost — параметр jwt-secret (user secrets), у репозиторій не потрапляє.</summary>
    public string SecretKey { get; set; } = "";
    /// <summary>Access token — 15 хвилин: короткий lifetime обмежує шкоду від викраденого токена.</summary>
    public int AccessTokenMinutes { get; set; } = 15;
    /// <summary>Refresh token — 7 днів, зберігається в БД, ротується при кожному використанні.</summary>
    public int RefreshTokenDays { get; set; } = 7;
}
