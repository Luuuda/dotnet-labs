using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Payments.Api.Services;
using Platform.ServiceDefaults.Security;

namespace Payments.Api.Controllers;

/// <summary>
/// Лаб. 09, таблиця 3.3.3: payments-api. Кожен endpoint вимагає свій permission; Permission Policies Keycloak видають
/// payments:* ЛИШЕ ролі admin, тож manager / user / guest отримують 403 на будь-який endpoint — платежі найчутливіший
/// ресурс системи (свідоме архітектурне рішення).
/// </summary>
[ApiController]
[Route("api/payments")]
[Authorize]
[Authorize(Policy = Scopes.PaymentsApi)]   // Ч. 2: scope payments_api (для Keycloak / Auth Service — будь-який payments:*)
[Produces("application/json")]
public sealed class PaymentsController(PaymentStore store, ILogger<PaymentsController> logger) : ControllerBase
{
    /// <summary>GET /payments — список платежів (payments:read).</summary>
    [HttpGet]
    [RequirePermission(Permissions.Payments.Read)]
    [ProducesResponseType<IReadOnlyList<PaymentDto>>(StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<PaymentDto>> List() => Ok(store.All());

    /// <summary>POST /payments/process — провести платіж (payments:process).</summary>
    [HttpPost("process")]
    [RequirePermission(Permissions.Payments.Process)]
    [ProducesResponseType<PaymentDto>(StatusCodes.Status201Created)]
    public ActionResult<PaymentDto> Process(ProcessPaymentRequest request)
    {
        var payment = store.Process(request, User.UserName() ?? "unknown");
        logger.LogInformation("Платіж {PaymentId}: бронювання {BookingId}, {Amount} {Currency}, провів {User}",
            payment.Id, payment.BookingId, payment.Amount, payment.Currency, payment.ProcessedBy);
        return Created($"/api/payments/{payment.Id}", payment);
    }

    /// <summary>POST /payments/refund — повернення коштів (payments:refund).</summary>
    [HttpPost("refund")]
    [RequirePermission(Permissions.Payments.Refund)]
    [ProducesResponseType<PaymentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public ActionResult<PaymentDto> Refund(RefundPaymentRequest request)
    {
        var refunded = store.Refund(request, User.UserName() ?? "unknown");
        if (refunded is null) return Problem(statusCode: 404, title: $"Платіж {request.PaymentId} не знайдено");
        logger.LogInformation("Повернення за платежем {PaymentId}, виконав {User}", refunded.Id, refunded.RefundedBy);
        return Ok(refunded);
    }
}
