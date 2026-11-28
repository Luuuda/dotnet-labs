using System.IdentityModel.Tokens.Jwt;
using Auth.Api.Data;
using Auth.Api.Options;
using Auth.Api.Services;
using Microsoft.Extensions.Options;

namespace Auth.Tests;

/// <summary>Лаб. 09: access token — 15 хв з claims userId / username / roles; refresh token — 7 днів, у БД лише хеш.</summary>
public sealed class JwtTokenServiceTests
{
    private static readonly JwtSettings Settings = new()
    {
        Issuer = "cinema-auth-service", Audience = "cinema-platform",
        SecretKey = "unit-test-secret-key-0123456789-0123456789-0123456789", AccessTokenMinutes = 15, RefreshTokenDays = 7
    };

    private readonly JwtTokenService _service = new(Options.Create(Settings), TimeProvider.System);
    private readonly ApplicationUser _user = new() { Id = "user-42", UserName = "olena", Email = "olena@cinema.local" };

    [Fact]
    public void Access_token_contains_user_id_username_and_roles_and_lives_15_minutes()
    {
        var token = _service.GenerateAccessToken(_user, ["User", "Admin"]);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token.Token);

        Assert.Equal("user-42", jwt.Subject);
        Assert.Equal("olena", jwt.Claims.Single(c => c.Type == "unique_name").Value);
        Assert.Equal(["User", "Admin"], jwt.Claims.Where(c => c.Type == "role").Select(c => c.Value));
        Assert.Equal("cinema-auth-service", jwt.Issuer);
        Assert.Contains("cinema-platform", jwt.Audiences);
        Assert.InRange((jwt.ValidTo - jwt.ValidFrom).TotalMinutes, 14.9, 15.1);
    }

    [Fact]
    public void Valid_token_is_validated_and_tampered_token_is_rejected()
    {
        var token = _service.GenerateAccessToken(_user, ["User"]).Token;
        var principal = _service.ValidateToken(token);
        Assert.Equal("user-42", principal?.FindFirst("sub")?.Value);

        var parts = token.Split('.');
        var tampered = parts[0] + "." + parts[1] + "." + new string('A', parts[2].Length);
        Assert.Null(_service.ValidateToken(tampered));
    }

    [Fact]
    public void Refresh_token_lives_7_days_and_only_its_hash_is_stored()
    {
        var (value, entity) = _service.GenerateRefreshToken("user-42", "127.0.0.1");

        Assert.NotEqual(value, entity.TokenHash);
        Assert.Equal(_service.HashRefreshToken(value), entity.TokenHash);
        Assert.InRange((entity.ExpiresAt - entity.CreatedAt).TotalDays, 6.99, 7.01);
        Assert.True(entity.IsActive);
        Assert.Equal("127.0.0.1", entity.CreatedByIp);
    }

    [Fact]
    public void Every_refresh_token_is_unique()
    {
        var values = Enumerable.Range(0, 50).Select(_ => _service.GenerateRefreshToken("u", null).Value).ToHashSet();
        Assert.Equal(50, values.Count);
    }
}
