using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Logging;

namespace Microsoft.Extensions.Hosting;

/// <summary>
/// Лаб. 10: у Kubernetes поди стартують паралельно — сервіс може запуститися раніше, ніж SQL Server / MongoDB у
/// сусідньому поді почне приймати з'єднання. Тому стартові операції з базою (міграції, сідінг ролей / клієнтів)
/// повторюються з паузою, а не валять процес з першої спроби (інакше — CrashLoopBackOff і помилки в логах).
/// Поки операція не завершилась, /health/startup і /health/ready ще не відповідають — под не отримує трафіку.
/// </summary>
public static class StartupRetry
{
    public static async Task RunWithRetryAsync(this WebApplication app, string operation, Func<Task> action,
        int attempts = 30, TimeSpan? delay = null, CancellationToken ct = default)
    {
        var pause = delay ?? TimeSpan.FromSeconds(5);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await action();
                if (attempt > 1) app.Logger.LogInformation("{Operation}: виконано зі спроби {Attempt}", operation, attempt);
                return;
            }
            catch (Exception ex) when (attempt < attempts && !ct.IsCancellationRequested)
            {
                app.Logger.LogWarning("{Operation}: залежність ще недоступна (спроба {Attempt}/{Attempts}: {Error}), повтор через {Delay} с",
                    operation, attempt, attempts, ex.GetBaseException().Message, pause.TotalSeconds);
                await Task.Delay(pause, ct);
            }
        }
    }
}
