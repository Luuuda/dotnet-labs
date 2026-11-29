using Auth.Api.Data;
using Auth.Api.Dtos;
using Auth.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Platform.ServiceDefaults.Security;

namespace Auth.Api.Controllers;

/// <summary>
/// Лаб. 09, Частина 1: керування користувачами й ролями. Admin-endpoints — <c>[Authorize(Roles = "Admin")]</c>;
/// owner-endpoints перевіряють, що userId з токена (claim sub) збігається з {id}, або користувач — Admin.
/// Ролі в JWT дозволяють перевірку без звернення до БД; нова роль потрапляє в токен під час наступного login / refresh.
/// </summary>
[ApiController]
[Route("users")]
[Authorize]
[Produces("application/json")]
public sealed class UsersController(
    UserManager<ApplicationUser> users,
    RoleManager<IdentityRole> roles,
    ApplicationDbContext db,
    ILogger<UsersController> logger) : ControllerBase
{
    /// <summary>Список користувачів (Admin).</summary>
    [HttpGet]
    [Authorize(Roles = AuthRoles.Admin)]
    [ProducesResponseType<PagedUsers>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedUsers>> List([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = users.Users.AsNoTracking().OrderBy(u => u.UserName);
        var total = await query.CountAsync(ct);
        var pageUsers = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var items = new List<UserDto>();
        foreach (var u in pageUsers) items.Add(TokenIssuer.ToDto(u, await users.GetRolesAsync(u)));
        return Ok(new PagedUsers(items, page, pageSize, total));
    }

    /// <summary>Дані користувача (власник або Admin).</summary>
    [HttpGet("{id}")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(string id)
    {
        if (!IsOwnerOrAdmin(id)) return Forbid();
        var user = await users.FindByIdAsync(id);
        return user is null ? NotFoundProblem(id) : Ok(TokenIssuer.ToDto(user, await users.GetRolesAsync(user)));
    }

    /// <summary>Оновити профіль: ім'я, телефон (власник або Admin).</summary>
    [HttpPut("{id}")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Update(string id, UpdateUserRequest request)
    {
        if (!IsOwnerOrAdmin(id)) return Forbid();
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFoundProblem(id);
        user.FullName = request.FullName ?? user.FullName;
        user.PhoneNumber = request.PhoneNumber ?? user.PhoneNumber;
        var result = await users.UpdateAsync(user);
        if (!result.Succeeded) return Problem(statusCode: 400, title: string.Join("; ", result.Errors.Select(e => e.Description)));
        logger.LogInformation("Профіль {UserId} оновлено користувачем {ActorId}", id, User.UserId());
        return Ok(TokenIssuer.ToDto(user, await users.GetRolesAsync(user)));
    }

    /// <summary>Видалити користувача (Admin). Refresh tokens видаляються каскадно.</summary>
    [HttpDelete("{id}")]
    [Authorize(Roles = AuthRoles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(string id)
    {
        if (id == User.UserId()) return Problem(statusCode: 409, title: "Адміністратор не може видалити власний обліковий запис");
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFoundProblem(id);
        await users.DeleteAsync(user);
        logger.LogInformation("Користувача {UserId} видалено адміністратором {ActorId}", id, User.UserId());
        return NoContent();
    }

    /// <summary>Історія refresh tokens (власник або Admin): коли створено, до коли діє, коли й чому відкликано.</summary>
    [HttpGet("{id}/refresh-tokens")]
    [ProducesResponseType<IReadOnlyList<RefreshTokenDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RefreshTokens(string id, CancellationToken ct)
    {
        if (!IsOwnerOrAdmin(id)) return Forbid();
        var list = await db.RefreshTokens.AsNoTracking().Where(t => t.UserId == id).OrderByDescending(t => t.CreatedAt).Take(50).ToListAsync(ct);
        return Ok(list.Select(t => new RefreshTokenDto(t.Id, t.CreatedAt, t.CreatedByIp, t.ExpiresAt, t.RevokedAt, t.RevokedByIp,
            t.RevokedReason, t.ReplacedByTokenHash is not null, t.IsActive)));
    }

    /// <summary>Ролі користувача (будь-який автентифікований).</summary>
    [HttpGet("{id}/roles")]
    [ProducesResponseType<IReadOnlyList<string>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRoles(string id)
    {
        var user = await users.FindByIdAsync(id);
        return user is null ? NotFoundProblem(id) : Ok(await users.GetRolesAsync(user));
    }

    /// <summary>Призначити роль (Admin). Ролі: User, Admin.</summary>
    [HttpPost("{id}/roles")]
    [Authorize(Roles = AuthRoles.Admin)]
    [ProducesResponseType<IReadOnlyList<string>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AddRole(string id, AssignRoleRequest request)
    {
        if (!await roles.RoleExistsAsync(request.Role))
            return Problem(statusCode: 400, title: $"Ролі «{request.Role}» немає. Допустимі: {string.Join(", ", IdentitySeeder.Roles)}");
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFoundProblem(id);
        if (!await users.IsInRoleAsync(user, request.Role)) await users.AddToRoleAsync(user, request.Role);
        logger.LogInformation("Користувачу {UserId} призначено роль {Role} (адміністратор {ActorId})", id, request.Role, User.UserId());
        return Ok(await users.GetRolesAsync(user));
    }

    /// <summary>Видалити роль (Admin).</summary>
    [HttpDelete("{id}/roles/{role}")]
    [Authorize(Roles = AuthRoles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RemoveRole(string id, string role)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFoundProblem(id);
        if (id == User.UserId() && role == AuthRoles.Admin)
            return Problem(statusCode: 409, title: "Адміністратор не може зняти роль Admin сам із себе");
        if (!await users.IsInRoleAsync(user, role)) return Problem(statusCode: 404, title: $"У користувача немає ролі «{role}»");
        await users.RemoveFromRoleAsync(user, role);
        logger.LogInformation("У користувача {UserId} знято роль {Role} (адміністратор {ActorId})", id, role, User.UserId());
        return NoContent();
    }

    /// <summary>Власник ({id} = sub з токена) або Admin.</summary>
    private bool IsOwnerOrAdmin(string id) => User.UserId() == id || User.IsInRole(AuthRoles.Admin);

    private ObjectResult NotFoundProblem(string id) => Problem(statusCode: 404, title: $"Користувача {id} не знайдено");
}
