using System.Diagnostics;
using CatalogService.Api.Infrastructure;
using CatalogService.Api.Metrics;
using CatalogService.Bll.Dtos;
using CatalogService.Bll.Services;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Platform.ServiceDefaults.Security;

namespace CatalogService.Api.Controllers;

/// <summary>Фільми. Контролер не звертається до DbContext — лише до IMovieService.</summary>
[ApiController]
[Authorize]   // Лаб. 09: лише з валідним JWT; кожен endpoint — [RequirePermission] (Ч. 3) і scope-політика (Ч. 2)
[Route("api/movies")]
[Produces("application/json")]
// Лаб. 07: операції запису вимірюються CatalogMetrics.MeasureAsync (і невдалі теж) і після успіху
// збільшують лічильник (movies.created, movies.updated, movies.deleted).
public sealed class MoviesController(IMovieService movies, CatalogMetrics metrics, ILogger<MoviesController> logger) : ApiControllerBase
{
    /// <summary>
    /// Список фільмів з пагінацією, фільтрацією та сортуванням (виконується в SQL: WHERE / ORDER BY / OFFSET-FETCH).
    /// Метадані — у тілі та в заголовках X-Total-Count і X-Pagination.
    /// </summary>
    [RequirePermission(Permissions.Products.Read)]
    [Authorize(Policy = "products.read")]
    [HttpGet]
    [ProducesResponseType<PagedResult<MovieListItemDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<MovieListItemDto>>> GetList(
        [FromQuery] MovieQuery query, [FromServices] IValidator<MovieQuery> validator, CancellationToken ct)
    {
        if (!await IsValidAsync(validator, query, ct)) return ValidationProblem(ModelState);
        query.PublishedOnly = !CanManageCatalog();                          // Лаб. 09: products:read без керування — лише публічні
        var page = await movies.GetListAsync(query, ct);
        AddPaginationHeaders(page);
        return Ok(page);
    }

    /// <summary>Картка фільму: деталі, жанри, найближчі сеанси (Eager Loading — один SQL-запит).</summary>
    [RequirePermission(Permissions.Products.Read)]
    [Authorize(Policy = "products.read")]
    [HttpGet("{id:int}")]
    [ProducesResponseType<MovieDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MovieDto>> GetById(int id, CancellationToken ct)
    {
        var movie = await movies.GetByIdAsync(id, ct);
        // Лаб. 09: неопублікований фільм бачать лише ті, хто керує каталогом; для інших його «немає» (404, а не 403)
        if (!movie.IsPublished && !CanManageCatalog())
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Не знайдено", detail: $"Фільм {id} не знайдено");
        return Ok(movie);
    }

    /// <summary>Керувати каталогом (бачити чернетки) може той, хто має products:update або products:publish.</summary>
    private bool CanManageCatalog()
    {
        var granted = PermissionAuthorizationHandler.GrantedPermissions(User);
        return granted.Contains(Permissions.Products.Update) || granted.Contains(Permissions.Products.Publish);
    }

    /// <summary>Додати фільм. Повторне створення з тією самою назвою та роком — 409.</summary>
    [RequirePermission(Permissions.Products.Create)]
    [Authorize(Policy = "products.write")]
    [HttpPost]
    [ProducesResponseType<MovieDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MovieDto>> Create(
        CreateMovieDto input, [FromServices] IValidator<CreateMovieDto> validator, CancellationToken ct)
    {
        if (!await IsValidAsync(validator, input, ct)) return ValidationProblem(ModelState);
        var created = await metrics.MeasureAsync("movie_create", () => movies.CreateAsync(input, ct));
        metrics.MovieCreated();
        Activity.Current?.SetTag("movie.id", created.Id);
        logger.LogInformation("API: фільм {MovieId} «{Title}» додано до каталогу", created.Id, created.Title);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    /// <summary>Оновити фільм (потрібен rowVersion з GET; застаріла версія — 409).</summary>
    [RequirePermission(Permissions.Products.Update)]
    [Authorize(Policy = "products.write")]
    [HttpPut("{id:int}")]
    [ProducesResponseType<MovieDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MovieDto>> Update(
        int id, UpdateMovieDto input, [FromServices] IValidator<UpdateMovieDto> validator, CancellationToken ct)
    {
        if (!await IsValidAsync(validator, input, ct)) return ValidationProblem(ModelState);
        var updated = await metrics.MeasureAsync("movie_update", () => movies.UpdateAsync(id, input, ct));
        metrics.MovieUpdated("details");
        return Ok(updated);
    }

    /// <summary>Видалити фільм (soft delete). Якщо є заплановані сеанси — 409.</summary>
    [RequirePermission(Permissions.Products.Delete)]
    [Authorize(Policy = "products.write")]
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await metrics.MeasureAsync("movie_delete", () => movies.DeleteAsync(id, ct));
        metrics.MovieDeleted();
        Activity.Current?.SetTag("movie.id", id);
        logger.LogInformation("API: фільм {MovieId} знято з каталогу", id);
        return NoContent();
    }

    /// <summary>
    /// Лаб. 09: опублікувати фільм (POST /products/{id}/publish з матриці): admin і manager — так, user і guest — 403.
    /// Повторна публікація нічого не змінює (200).
    /// </summary>
    [RequirePermission(Permissions.Products.Publish)]
    [Authorize(Policy = "products.write")]
    [HttpPost("{id:int}/publish")]
    [ProducesResponseType<MovieDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MovieDto>> Publish(int id, CancellationToken ct)
    {
        var movie = await metrics.MeasureAsync("movie_publish", () => movies.PublishAsync(id, ct));
        Activity.Current?.SetTag("movie.id", id);
        logger.LogInformation("API: фільм {MovieId} опубліковано ({User})", id, User.UserName());
        return Ok(movie);
    }

    /// <summary>Прив'язати жанр (запис у проміжну сутність MovieGenres з AddedAt). Дубль — 409.</summary>
    [RequirePermission(Permissions.Products.Update)]
    [Authorize(Policy = "products.write")]
    [HttpPost("{id:int}/genres")]
    [ProducesResponseType<MovieDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MovieDto>> AddGenre(
        int id, AssignGenreDto input, [FromServices] IValidator<AssignGenreDto> validator, CancellationToken ct)
    {
        if (!await IsValidAsync(validator, input, ct)) return ValidationProblem(ModelState);
        var movie = await metrics.MeasureAsync("movie_genre_add", () => movies.AddGenreAsync(id, input, ct));
        metrics.MovieUpdated("genres");
        return Ok(movie);
    }

    /// <summary>Відв'язати жанр.</summary>
    [RequirePermission(Permissions.Products.Update)]
    [Authorize(Policy = "products.write")]
    [HttpDelete("{id:int}/genres/{genreId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RemoveGenre(int id, int genreId, CancellationToken ct)
    {
        await metrics.MeasureAsync("movie_genre_remove", () => movies.RemoveGenreAsync(id, genreId, ct));
        metrics.MovieUpdated("genres");
        return NoContent();
    }
}
