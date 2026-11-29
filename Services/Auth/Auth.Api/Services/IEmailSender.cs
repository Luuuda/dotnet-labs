using System.Collections.Concurrent;

namespace Auth.Api.Services;

/// <summary>Надсилання листів (підтвердження email, скидання пароля).</summary>
public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body, IReadOnlyDictionary<string, string> data, CancellationToken ct = default);
}

/// <summary>Лист, «надісланий» mock-сервісом (у development).</summary>
public sealed record SentEmail(DateTime SentAt, string To, string Subject, string Body, IReadOnlyDictionary<string, string> Data);

/// <summary>
/// Mock email service для development: лист не відправляється, а пишеться в лог і в пам'ять (останні 100).
/// У Development листи доступні через GET /auth/dev/emails — так демонстрація й тести отримують токени підтвердження
/// email і скидання пароля. У production замість нього реєструється SMTP / SendGrid-реалізація IEmailSender.
/// </summary>
public sealed class MockEmailSender(ILogger<MockEmailSender> logger) : IEmailSender
{
    private readonly ConcurrentQueue<SentEmail> _sent = new();

    public IReadOnlyList<SentEmail> Sent => _sent.ToArray();

    public Task SendAsync(string to, string subject, string body, IReadOnlyDictionary<string, string> data, CancellationToken ct = default)
    {
        _sent.Enqueue(new SentEmail(DateTime.UtcNow, to, subject, body, data));
        while (_sent.Count > 100) _sent.TryDequeue(out _);
        logger.LogInformation("Mock email → {To}: «{Subject}»\n{Body}", to, subject, body);
        return Task.CompletedTask;
    }
}
