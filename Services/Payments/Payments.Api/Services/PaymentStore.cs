using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;

namespace Payments.Api.Services;

public sealed record PaymentDto(Guid Id, long BookingId, decimal Amount, string Currency, string Status, DateTime CreatedAt,
    string ProcessedBy, DateTime? RefundedAt, string? RefundedBy, string? RefundReason);

public sealed record ProcessPaymentRequest
{
    [Range(1, long.MaxValue)] public long BookingId { get; init; }
    [Range(typeof(decimal), "0.01", "1000000", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public decimal Amount { get; init; }
    [RegularExpression("^(UAH|USD|EUR)$")] public string Currency { get; init; } = "UAH";
}

public sealed record RefundPaymentRequest
{
    [Required] public Guid PaymentId { get; init; }
    [StringLength(300)] public string? Reason { get; init; }
}

/// <summary>Заглушка платіжного шлюзу: платежі в пам'яті процесу (достатньо для перевірки доступу).</summary>
public sealed class PaymentStore
{
    private readonly ConcurrentDictionary<Guid, PaymentDto> _payments = new();

    public IReadOnlyList<PaymentDto> All() => _payments.Values.OrderByDescending(p => p.CreatedAt).ToList();

    public PaymentDto Process(ProcessPaymentRequest request, string actor)
    {
        var payment = new PaymentDto(Guid.NewGuid(), request.BookingId, request.Amount, request.Currency, "Succeeded",
            DateTime.UtcNow, actor, null, null, null);
        _payments[payment.Id] = payment;
        return payment;
    }

    public PaymentDto? Refund(RefundPaymentRequest request, string actor)
    {
        if (!_payments.TryGetValue(request.PaymentId, out var payment)) return null;
        var refunded = payment with { Status = "Refunded", RefundedAt = DateTime.UtcNow, RefundedBy = actor, RefundReason = request.Reason };
        _payments[payment.Id] = refunded;
        return refunded;
    }
}
