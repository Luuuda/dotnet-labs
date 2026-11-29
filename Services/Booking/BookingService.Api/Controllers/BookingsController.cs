using System.Diagnostics;
using BookingService.Api.Metrics;
using BookingService.Bll.Dtos;
using BookingService.Bll.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Platform.ServiceDefaults.Security;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace BookingService.Api.Controllers;

/// <summary>
/// Бронювання. Контролер лише перекладає HTTP ↔ виклики сервісу; статуси помилок (404/409/400)
/// формує глобальний DomainExceptionHandler.
/// </summary>
[ApiController]
[Authorize]                                                 // Лаб. 09: лише з валідним JWT (будь-який з трьох IdP)
[Route("api/bookings")]
[Produces("application/json")]
// Лаб. 07: кожна бізнес-операція проходить через BookingMetrics.MeasureAsync (тривалість і для невдалих
// виконань), а після успіху збільшує свій лічильник (bookings.created, bookings.paid…).
public sealed class BookingsController(IBookingService bookings, BookingMetrics metrics, ILogger<BookingsController> logger) : ControllerBase
{
    /// <summary>Бронювання з квитками та історією статусів.</summary>
    [RequirePermission(Permissions.Orders.Read)]          // Лаб. 09, Ч. 3: permission orders:read
    [Authorize(Policy = "orders.read")]                         // Лаб. 09, Ч. 2: OAuth-scope IdentityServer
    [HttpGet("{id:long}")]
    [ProducesResponseType<BookingDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BookingDto>> GetById(long id, CancellationToken ct)
    {
        var booking = await bookings.GetAsync(id, ct);
        // Лаб. 09: claims у бізнес-логіці — звичайний користувач бачить лише власні бронювання (email з токена)
        if (!User.SeesAllData() && !string.Equals(booking.ContactEmail, User.Email(), StringComparison.OrdinalIgnoreCase))
            return Problem(statusCode: StatusCodes.Status404NotFound, title: $"Бронювання {id} не знайдено");
        return Ok(booking);
    }

    /// <summary>
    /// Лаб. 09: список бронювань (GET /orders з матриці). Admin / manager / сервіс бачать усі; звичайний користувач —
    /// лише власні (email клієнта або контактний email = claim email з JWT).
    /// </summary>
    [RequirePermission(Permissions.Orders.Read)]
    [Authorize(Policy = "orders.read")]
    [HttpGet]
    [ProducesResponseType<PagedResult<BookingSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<BookingSummaryDto>>> List(
        [FromQuery] string? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var ownerEmail = User.SeesAllData() ? null : User.Email() ?? "—";
        return Ok(await bookings.ListAsync(ownerEmail, status, page, pageSize, ct));
    }

    /// <summary>Лаб. 09: оновити контактні дані бронювання (PUT /orders/{id}; manager — так, user — 403).</summary>
    [RequirePermission(Permissions.Orders.Update)]
    [Authorize(Policy = "orders.write")]
    [HttpPut("{id:long}")]
    [ProducesResponseType<BookingDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<BookingDto>> Update(long id, UpdateBookingDto input, CancellationToken ct)
        => Ok(await bookings.UpdateAsync(id, input, User.UserName() ?? "booking-api", ct));

    /// <summary>
    /// Створити бронювання (одна транзакція: Bookings + BookingDetails + Tickets + History).
    /// Ціна й назва фільму записуються в квиток як знімок.
    /// </summary>
    [RequirePermission(Permissions.Orders.Create)]          // Лаб. 09, Ч. 3: permission orders:create
    [Authorize(Policy = "orders.write")]                         // Лаб. 09, Ч. 2: OAuth-scope IdentityServer
    [HttpPost]
    [ProducesResponseType<BookingDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<BookingDto>> Create(CreateBookingDto input, CancellationToken ct)
    {
        var created = await metrics.MeasureAsync("create", () => bookings.CreateAsync(input, ct));
        metrics.BookingCreated(created.Status, created.Channel);
        Activity.Current?.SetTag("booking.id", created.Id);           // бізнес-атрибути на span HTTP-запиту
        Activity.Current?.SetTag("booking.status", created.Status);
        logger.LogInformation("API: бронювання {BookingId} створено через канал {Channel}, статус {Status}",
            created.Id, created.Channel, created.Status);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    /// <summary>Підтвердити місця (Submitted → AwaitingValidation → SeatsConfirmed). Повторне підтвердження — 409.</summary>
    [RequirePermission(Permissions.Orders.Approve)]          // Лаб. 09, Ч. 3: permission orders:approve
    [Authorize(Policy = "orders.write")]                         // Лаб. 09, Ч. 2: OAuth-scope IdentityServer
    [HttpPost("{id:long}/approve")]                              // Лаб. 09: POST /orders/{id}/approve з матриці
    [HttpPost("{id:long}/confirm")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Confirm(long id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] BookingActionDto? action, CancellationToken ct)
    {
        await metrics.MeasureAsync("confirm", () => bookings.ConfirmAsync(id, action, ct));
        metrics.BookingConfirmed();
        Activity.Current?.SetTag("booking.id", id);
        logger.LogInformation("API: бронювання {BookingId} підтверджено", id);
        return NoContent();
    }

    /// <summary>
    /// Оплатити (одна транзакція з двох репозиторіїв: Payments + Bookings → Paid).
    /// Повторний запит з тим самим Idempotency-Key / externalTransactionId повертає ту саму оплату (200).
    /// </summary>
    [RequirePermission(Permissions.Orders.Update)]          // Лаб. 09, Ч. 3: permission orders:update
    [Authorize(Policy = "orders.write")]                         // Лаб. 09, Ч. 2: OAuth-scope IdentityServer
    [HttpPost("{id:long}/pay")]
    [ProducesResponseType<PaymentDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<PaymentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PaymentDto>> Pay(long id, PayBookingDto input,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CancellationToken ct)
    {
        var result = await metrics.MeasureAsync("pay", () => bookings.PayAsync(id, input, idempotencyKey, ct));
        if (!result.Replayed) metrics.BookingPaid(input.Provider);     // повтор з тим самим ключем — не нова оплата
        Activity.Current?.SetTag("booking.id", id);
        Activity.Current?.SetTag("payment.replayed", result.Replayed);
        logger.LogInformation("API: оплата {PaymentId} бронювання {BookingId}, повторний запит: {Replayed}",
            result.Payment.Id, id, result.Replayed);
        return result.Replayed
            ? Ok(result.Payment)
            : CreatedAtAction(nameof(Payments), new { id }, result.Payment);
    }

    /// <summary>Видати квитки (Paid → Issued). Для неоплаченого бронювання — 409.</summary>
    [RequirePermission(Permissions.Orders.Approve)]          // Лаб. 09, Ч. 3: permission orders:approve
    [Authorize(Policy = "orders.write")]                         // Лаб. 09, Ч. 2: OAuth-scope IdentityServer
    [HttpPost("{id:long}/issue")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Issue(long id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] BookingActionDto? action, CancellationToken ct)
    {
        await metrics.MeasureAsync("issue", () => bookings.IssueAsync(id, action, ct));
        metrics.BookingIssued();
        return NoContent();
    }

    /// <summary>Скасувати (лише до оплати); місця звільняються.</summary>
    [RequirePermission(Permissions.Orders.Update)]          // Лаб. 09, Ч. 3: permission orders:update
    [Authorize(Policy = "orders.write")]                         // Лаб. 09, Ч. 2: OAuth-scope IdentityServer
    [HttpPost("{id:long}/cancel")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Cancel(long id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] BookingActionDto? action, CancellationToken ct)
    {
        await metrics.MeasureAsync("cancel", () => bookings.CancelAsync(id, action, ct));
        metrics.BookingCancelled();
        Activity.Current?.SetTag("booking.id", id);
        logger.LogInformation("API: бронювання {BookingId} скасовано", id);
        return NoContent();
    }

    /// <summary>Оплати бронювання.</summary>
    [RequirePermission(Permissions.Orders.Read)]          // Лаб. 09, Ч. 3: permission orders:read
    [Authorize(Policy = "orders.read")]                         // Лаб. 09, Ч. 2: OAuth-scope IdentityServer
    [HttpGet("{id:long}/payments")]
    [ProducesResponseType<IReadOnlyList<PaymentDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<PaymentDto>>> Payments(long id, CancellationToken ct)
        => Ok(await bookings.GetPaymentsAsync(id, ct));

    /// <summary>Видалити (soft delete) — лише скасоване бронювання, інакше 409.</summary>
    [RequirePermission(Permissions.Orders.Delete)]          // Лаб. 09, Ч. 3: permission orders:delete
    [Authorize(Policy = "orders.write")]                         // Лаб. 09, Ч. 2: OAuth-scope IdentityServer
    [HttpDelete("{id:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(long id, CancellationToken ct)
    {
        await metrics.MeasureAsync("delete", () => bookings.DeleteAsync(id, ct));
        return NoContent();
    }
}
