using System.Text;
using Auth.Api.Data;
using Auth.Api.Dtos;
using Auth.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Platform.ServiceDefaults.Security;

namespace Auth.Api.Controllers;

/// <summary>
/// Лаб. 09, Частина 1: реєстрація, вхід, refresh / revoke, logout, підтвердження email, відновлення й зміна пароля.
/// Access token повертається в тілі відповіді, refresh token — у HttpOnly cookie <c>refresh_token</c> (Path=/auth).
/// Токени підтвердження email і скидання пароля одноразові й мають термін дії (Identity:EmailTokenLifespanHours).
/// </summary>
[ApiController]
[Route("auth")]
[Produces("application/json")]
public sealed class AuthController(
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    TokenIssuer tokens,
    IEmailSender email,
    IConfiguration config,
    ILogger<AuthController> logger) : ControllerBase
{
    /// <summary>Реєстрація: користувач з роллю User, EmailConfirmed = false, лист з токеном підтвердження.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType<UserDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken ct)
    {
        if (await users.FindByEmailAsync(request.Email) is not null || await users.FindByNameAsync(request.UserName) is not null)
            return Problem(statusCode: 409, title: "Користувач з таким ім'ям або email уже існує");

        var user = new ApplicationUser { UserName = request.UserName, Email = request.Email, FullName = request.FullName };
        var result = await users.CreateAsync(user, request.Password);       // вимоги до пароля — AddIdentity (Program.cs)
        if (!result.Succeeded) return IdentityProblem(result);
        await users.AddToRoleAsync(user, AuthRoles.User);                   // роль User — автоматично
        await SendVerificationAsync(user, ct);

        logger.LogInformation("Зареєстровано користувача {UserId} ({UserName}), лист підтвердження надіслано", user.Id, user.UserName);
        return CreatedAtAction(nameof(UsersController.Get), "Users", new { id = user.Id },
            TokenIssuer.ToDto(user, [AuthRoles.User]));
    }

    /// <summary>Вхід: access token (15 хв) у тілі, refresh token (7 днів) у HttpOnly cookie. Непідтверджений email — 403.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct)
    {
        var user = request.Login.Contains('@') ? await users.FindByEmailAsync(request.Login) : await users.FindByNameAsync(request.Login);
        if (user is null) return Problem(statusCode: 401, title: "Невірне ім'я користувача або пароль");

        // lockoutOnFailure: 5 невдалих спроб → блокування (Lockout у AddIdentity); RequireConfirmedEmail → IsNotAllowed
        var result = await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (result.IsLockedOut)
            return Problem(statusCode: 403, title: "Обліковий запис тимчасово заблоковано після невдалих спроб входу");
        if (result.IsNotAllowed)
            return Problem(statusCode: 403, title: "Email не підтверджено", detail: "Підтвердьте email (POST /auth/verify-email) або запросіть лист повторно (POST /auth/resend-verification)");
        if (!result.Succeeded) return Problem(statusCode: 401, title: "Невірне ім'я користувача або пароль");

        user.LastLoginAt = DateTime.UtcNow;
        await users.UpdateAsync(user);
        logger.LogInformation("Вхід користувача {UserId} ({UserName})", user.Id, user.UserName);
        return Ok(await tokens.IssueAsync(user, HttpContext, ct));
    }

    /// <summary>Новий access token за refresh token з cookie; старий refresh token відкликається (rotation).</summary>
    [HttpPost("refresh-token")]
    [AllowAnonymous]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> RefreshToken([FromBody] RefreshTokenRequest? request, CancellationToken ct)
    {
        var value = Request.Cookies[TokenIssuer.RefreshCookie] ?? request?.RefreshToken;
        if (string.IsNullOrEmpty(value)) return Problem(statusCode: 401, title: "Немає refresh token (cookie refresh_token)");
        var (response, error) = await tokens.RefreshAsync(value, HttpContext, ct);
        if (response is null)
        {
            TokenIssuer.DeleteCookie(HttpContext);
            return Problem(statusCode: 401, title: error);
        }
        return Ok(response);
    }

    /// <summary>Відкликати refresh token (з тіла або cookie). Чужий токен може відкликати лише Admin.</summary>
    [HttpPost("revoke-token")]
    [Authorize]
    [ProducesResponseType<MessageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RevokeToken([FromBody] RefreshTokenRequest? request, CancellationToken ct)
    {
        var value = request?.RefreshToken ?? Request.Cookies[TokenIssuer.RefreshCookie];
        if (string.IsNullOrEmpty(value)) return Problem(statusCode: 400, title: "Вкажіть refreshToken або передайте cookie refresh_token");
        var token = await tokens.FindAsync(value, ct);
        if (token is null || (token.UserId != User.UserId() && !User.IsInRole(AuthRoles.Admin)))
            return Problem(statusCode: 404, title: "Refresh token не знайдено");
        if (!token.IsActive) return Problem(statusCode: 409, title: "Refresh token уже неактивний");

        await tokens.RevokeAsync(token, TokenIssuer.Ip(HttpContext), $"Відкликано користувачем {User.UserName()}", ct);
        if (request?.RefreshToken is null) TokenIssuer.DeleteCookie(HttpContext);
        return Ok(new MessageResponse("Refresh token відкликано"));
    }

    /// <summary>Logout: відкликати refresh token поточного сеансу й видалити cookie. Access token живе до 15 хв.</summary>
    [HttpPost("logout")]
    [Authorize]
    [ProducesResponseType<MessageResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        var value = Request.Cookies[TokenIssuer.RefreshCookie];
        if (!string.IsNullOrEmpty(value) && await tokens.FindAsync(value, ct) is { } token && token.UserId == User.UserId())
            await tokens.RevokeAsync(token, TokenIssuer.Ip(HttpContext), "Logout", ct);
        TokenIssuer.DeleteCookie(HttpContext);
        logger.LogInformation("Logout користувача {UserId}", User.UserId());
        return Ok(new MessageResponse("Вихід виконано, refresh token відкликано"));
    }

    /// <summary>Підтвердити email за токеном з листа. Токен одноразовий: після підтвердження security stamp оновлюється.</summary>
    [HttpPost("verify-email")]
    [AllowAnonymous]
    [ProducesResponseType<MessageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> VerifyEmail(VerifyEmailRequest request)
    {
        var user = await users.FindByIdAsync(request.UserId);
        if (user is null) return Problem(statusCode: 400, title: "Недійсний токен підтвердження");
        if (user.EmailConfirmed) return Problem(statusCode: 400, title: "Email уже підтверджено — токен більше не діє");

        var result = await users.ConfirmEmailAsync(user, Decode(request.Token));
        if (!result.Succeeded) return Problem(statusCode: 400, title: "Недійсний або прострочений токен підтвердження");
        await users.UpdateSecurityStampAsync(user);                         // інші видані токени підтвердження стають недійсними
        logger.LogInformation("Email користувача {UserId} підтверджено", user.Id);
        return Ok(new MessageResponse("Email підтверджено, тепер можна увійти"));
    }

    /// <summary>Повторний лист підтвердження. Відповідь однакова для будь-якого email (не розкриває, чи є такий користувач).</summary>
    [HttpPost("resend-verification")]
    [AllowAnonymous]
    [ProducesResponseType<MessageResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ResendVerification(EmailRequest request, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(request.Email);
        if (user is { EmailConfirmed: false })
        {
            await users.UpdateSecurityStampAsync(user);                     // попередній токен підтвердження більше не діє
            await SendVerificationAsync(user, ct);
        }
        return Ok(new MessageResponse("Якщо email зареєстровано й не підтверджено, лист надіслано повторно"));
    }

    /// <summary>Запит на скидання пароля: лист з одноразовим токеном. Відповідь однакова для будь-якого email.</summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [ProducesResponseType<MessageResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ForgotPassword(EmailRequest request, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(request.Email);
        if (user is { EmailConfirmed: true })
        {
            var token = Encode(await users.GeneratePasswordResetTokenAsync(user));
            var link = $"{config["Auth:PublicBaseUrl"]}/reset-password?email={Uri.EscapeDataString(user.Email!)}&token={token}";
            await email.SendAsync(user.Email!, "Cinema: скидання пароля",
                $"Щоб задати новий пароль, перейдіть за посиланням (діє {config["Identity:EmailTokenLifespanHours"] ?? "24"} год, одноразове):\n{link}",
                new Dictionary<string, string> { ["type"] = "reset-password", ["email"] = user.Email!, ["token"] = token }, ct);
            logger.LogInformation("Лист скидання пароля надіслано користувачу {UserId}", user.Id);
        }
        return Ok(new MessageResponse("Якщо email зареєстровано, лист для скидання пароля надіслано"));
    }

    /// <summary>Скинути пароль за токеном. Після скидання всі refresh tokens користувача відкликаються.</summary>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    [ProducesResponseType<MessageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(request.Email);
        if (user is null) return Problem(statusCode: 400, title: "Недійсний або прострочений токен скидання пароля");

        // ResetPasswordAsync оновлює security stamp — той самий токен удруге вже не спрацює (одноразовий)
        var result = await users.ResetPasswordAsync(user, Decode(request.Token), request.NewPassword);
        if (!result.Succeeded)
            return result.Errors.Any(e => e.Code == "InvalidToken")
                ? Problem(statusCode: 400, title: "Недійсний або прострочений токен скидання пароля")
                : IdentityProblem(result);

        await users.ResetAccessFailedCountAsync(user);
        await users.SetLockoutEndDateAsync(user, null);
        var revoked = await tokens.RevokeAllAsync(user.Id, TokenIssuer.Ip(HttpContext), "Скидання пароля", ct);
        logger.LogInformation("Пароль користувача {UserId} скинуто, відкликано {Count} refresh tokens", user.Id, revoked);
        return Ok(new MessageResponse($"Пароль змінено; відкликано активних сеансів: {revoked}. Увійдіть з новим паролем"));
    }

    /// <summary>Змінити пароль (потрібен поточний). Усі refresh tokens відкликаються — інші пристрої мають увійти знову.</summary>
    [HttpPost("change-password")]
    [Authorize]
    [ProducesResponseType<MessageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(User.UserId() ?? "");
        if (user is null) return Problem(statusCode: 401, title: "Користувача з токена не знайдено");
        var result = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded) return IdentityProblem(result);
        var revoked = await tokens.RevokeAllAsync(user.Id, TokenIssuer.Ip(HttpContext), "Зміна пароля", ct);
        TokenIssuer.DeleteCookie(HttpContext);
        logger.LogInformation("Пароль користувача {UserId} змінено, відкликано {Count} refresh tokens", user.Id, revoked);
        return Ok(new MessageResponse("Пароль змінено; усі сеанси завершено — увійдіть знову"));
    }

    /// <summary>Development: листи mock email service (токени підтвердження email і скидання пароля для демонстрації).</summary>
    [HttpGet("dev/emails")]
    [AllowAnonymous]
    [ApiExplorerSettings(IgnoreApi = true)]
    public IActionResult DevEmails([FromServices] IWebHostEnvironment env, [FromQuery] string? to)
    {
        if (!env.IsDevelopment() || email is not MockEmailSender mock) return NotFound();
        return Ok(mock.Sent.Where(m => to is null || string.Equals(m.To, to, StringComparison.OrdinalIgnoreCase)).Reverse());
    }

    private async Task SendVerificationAsync(ApplicationUser user, CancellationToken ct)
    {
        var token = Encode(await users.GenerateEmailConfirmationTokenAsync(user));
        var link = $"{config["Auth:PublicBaseUrl"]}/verify-email?userId={user.Id}&token={token}";
        await email.SendAsync(user.Email!, "Cinema: підтвердіть email",
            $"Вітаємо, {user.UserName}! Підтвердіть email (посилання діє {config["Identity:EmailTokenLifespanHours"] ?? "24"} год, одноразове):\n{link}",
            new Dictionary<string, string> { ["type"] = "verify-email", ["userId"] = user.Id, ["token"] = token }, ct);
    }

    private static string Encode(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    private static string Decode(string token)
    {
        try { return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token)); }
        catch (FormatException) { return token; }
    }

    private IActionResult IdentityProblem(IdentityResult result)
    {
        foreach (var e in result.Errors) ModelState.AddModelError(e.Code, e.Description);
        return ValidationProblem(ModelState);
    }
}
