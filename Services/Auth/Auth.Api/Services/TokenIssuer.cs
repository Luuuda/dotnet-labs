using Auth.Api.Data;
using Auth.Api.Dtos;
using Auth.Api.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Auth.Api.Services;

/// <summary>
/// Видача пари токенів і робота з refresh tokens: збереження (хеш), rotation, відкликання, виявлення повторного
/// використання вже відкликаного токена (ознака викрадення — відкликаються всі активні токени користувача).
/// </summary>
public sealed class TokenIssuer(
    ApplicationDbContext db,
    UserManager<ApplicationUser> users,
    IJwtTokenService jwt,
    IOptions<JwtSettings> settings,
    TimeProvider clock,
    ILogger<TokenIssuer> logger)
{
    public const string RefreshCookie = "refresh_token";

    /// <summary>Нова пара: access token (у тілі відповіді) і refresh token (у HttpOnly cookie).</summary>
    public async Task<AuthResponse> IssueAsync(ApplicationUser user, HttpContext http, CancellationToken ct)
    {
        var roles = await users.GetRolesAsync(user);
        var access = jwt.GenerateAccessToken(user, roles);
        var (value, entity) = jwt.GenerateRefreshToken(user.Id, Ip(http));
        db.RefreshTokens.Add(entity);
        await db.SaveChangesAsync(ct);
        SetCookie(http, value, entity.ExpiresAt);
        return new AuthResponse(access.Token, "Bearer", access.ExpiresAt,
            (int)(access.ExpiresAt - clock.GetUtcNow().UtcDateTime).TotalSeconds, ToDto(user, roles));
    }

    /// <summary>
    /// Rotation: старий refresh token відкликається (ReplacedBy = новий), видається нова пара.
    /// Відкликаний токен, пред'явлений повторно, — ознака викрадення: відкликаються всі активні токени користувача.
    /// </summary>
    public async Task<(AuthResponse? Response, string? Error)> RefreshAsync(string value, HttpContext http, CancellationToken ct)
    {
        var hash = jwt.HashRefreshToken(value);
        var token = await db.RefreshTokens.Include(t => t.User).SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token?.User is null) return (null, "Refresh token не знайдено");

        if (token.IsRevoked)
        {
            var revoked = await RevokeAllAsync(token.UserId, Ip(http), "Повторне використання відкликаного refresh token", ct);
            logger.LogWarning("Повторне використання відкликаного refresh token користувача {UserId}: відкликано ще {Count} активних токенів",
                token.UserId, revoked);
            return (null, "Refresh token відкликано");
        }
        if (token.IsExpired) return (null, "Термін дії refresh token минув");
        if (await users.IsLockedOutAsync(token.User)) return (null, "Обліковий запис заблоковано");

        var roles = await users.GetRolesAsync(token.User);
        var access = jwt.GenerateAccessToken(token.User, roles);
        var (newValue, newEntity) = jwt.GenerateRefreshToken(token.UserId, Ip(http));
        token.RevokedAt = clock.GetUtcNow().UtcDateTime;
        token.RevokedByIp = Ip(http);
        token.RevokedReason = "Замінено новим (rotation)";
        token.ReplacedByTokenHash = newEntity.TokenHash;
        db.RefreshTokens.Add(newEntity);
        await db.SaveChangesAsync(ct);
        SetCookie(http, newValue, newEntity.ExpiresAt);
        logger.LogInformation("Refresh token користувача {UserId} ротовано", token.UserId);
        return (new AuthResponse(access.Token, "Bearer", access.ExpiresAt,
            (int)(access.ExpiresAt - clock.GetUtcNow().UtcDateTime).TotalSeconds, ToDto(token.User, roles)), null);
    }

    /// <summary>Відкликати один токен. Повертає UserId власника або null, якщо токен не знайдено / уже неактивний.</summary>
    public async Task<RefreshToken?> FindAsync(string value, CancellationToken ct)
    {
        var hash = jwt.HashRefreshToken(value);
        return await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
    }

    public async Task RevokeAsync(RefreshToken token, string? ip, string reason, CancellationToken ct)
    {
        if (!token.IsActive) return;
        token.RevokedAt = clock.GetUtcNow().UtcDateTime;
        token.RevokedByIp = ip;
        token.RevokedReason = reason;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Відкликати всі активні refresh tokens користувача (скидання / зміна пароля, повторне використання).</summary>
    public async Task<int> RevokeAllAsync(string userId, string? ip, string reason, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var active = await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null && t.ExpiresAt > now).ToListAsync(ct);
        foreach (var t in active)
        {
            t.RevokedAt = now;
            t.RevokedByIp = ip;
            t.RevokedReason = reason;
        }
        await db.SaveChangesAsync(ct);
        return active.Count;
    }

    /// <summary>Refresh token — лише в HttpOnly cookie: JavaScript сторінки (XSS) не може його прочитати.</summary>
    public void SetCookie(HttpContext http, string value, DateTime expiresAt) =>
        http.Response.Cookies.Append(RefreshCookie, value, new CookieOptions
        {
            HttpOnly = true,
            Secure = http.Request.IsHttps,          // у розробці платформа працює по HTTP; у production — завжди HTTPS
            SameSite = SameSiteMode.Strict,
            Path = "/auth",                         // cookie йде лише на /auth/* (refresh-token, revoke-token, logout)
            Expires = expiresAt,
            IsEssential = true
        });

    public static void DeleteCookie(HttpContext http) =>
        http.Response.Cookies.Delete(RefreshCookie, new CookieOptions { Path = "/auth", HttpOnly = true, SameSite = SameSiteMode.Strict });

    public static string? Ip(HttpContext http) =>
        http.Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim() ?? http.Connection.RemoteIpAddress?.ToString();

    public static UserDto ToDto(ApplicationUser u, IEnumerable<string> roles) => new()
    {
        Id = u.Id, UserName = u.UserName ?? "", Email = u.Email, EmailConfirmed = u.EmailConfirmed, FullName = u.FullName,
        PhoneNumber = u.PhoneNumber, CreatedAt = u.CreatedAt, LastLoginAt = u.LastLoginAt, LockoutEnd = u.LockoutEnd,
        Roles = roles.ToList()
    };

    public int AccessTokenMinutes => settings.Value.AccessTokenMinutes;
}
