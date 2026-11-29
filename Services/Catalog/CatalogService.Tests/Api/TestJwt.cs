using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Platform.ServiceDefaults.Security;

namespace CatalogService.Tests.Api;

/// <summary>
/// Лаб. 09: API-тести проходять справжній конвеєр автентифікації — токен «як від Auth Service» (issuer, audience,
/// HS256 з development-секретом, роль Admin), тож перевіряються і [Authorize], і [RequirePermission].
/// </summary>
public static class TestJwt
{
    public static string Create(string role = "Admin", string userId = "test-admin", string email = "admin@cinema.local") =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = PlatformAuth.DefaultAuthServiceIssuer,
            Audience = PlatformAuth.DefaultAuthServiceAudience,
            Expires = DateTime.UtcNow.AddMinutes(15),
            Claims = new Dictionary<string, object>
            {
                ["sub"] = userId, ["unique_name"] = userId, ["email"] = email, ["role"] = new[] { role }
            },
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(PlatformAuth.DevelopmentOnlySecret)), SecurityAlgorithms.HmacSha256)
        });
}
