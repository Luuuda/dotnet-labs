using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace BookingService.Dal.Infrastructure;

/// <summary>
/// Готує ПОРОЖНЮ базу (контейнер SQL Server, який піднімає Aspire): якщо таблиць ще немає,
/// послідовно виконує скрипти Лаб. 01 — 01_schema → 02_procedures → 03_seed.
/// Скрипти ідемпотентні, тож повторний запуск нічого не дублює.
/// Для наявної бази з Лаб. 01 нічого не робить.
/// </summary>
public sealed partial class DatabaseBootstrapper(string connectionString, ILogger<DatabaseBootstrapper> logger)
{
    private static readonly string[] Scripts = ["01_schema.sql", "02_procedures.sql", "03_seed.sql"];

    public async Task EnsureSchemaAsync(CancellationToken ct = default)
    {
        await EnsureDatabaseExistsAsync(ct);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);

        await using (var check = new SqlCommand("SELECT OBJECT_ID(N'dbo.Bookings', N'U')", connection))
        {
            if (await check.ExecuteScalarAsync(ct) is not DBNull and not null)
            {
                logger.LogInformation("База {Database} вже містить схему — скрипти не застосовуються", connection.Database);
                await EnsureTablesAddedLaterAsync(connection, ct);
                return;
            }
        }

        logger.LogWarning("База {Database} порожня — застосовую скрипти Лаб. 01", connection.Database);
        foreach (var script in Scripts)
        {
            var text = ReadScript(script);
            foreach (var batch in GoSeparator().Split(text).Where(b => !string.IsNullOrWhiteSpace(b)))
            {
                await using var command = new SqlCommand(batch, connection) { CommandTimeout = 120 };
                await command.ExecuteNonQueryAsync(ct);
            }
            logger.LogInformation("Застосовано {Script}", script);
        }
    }

    /// <summary>
    /// Лаб. 08: у базі, створеній раніше, може не бути змін, доданих у schema.sql пізніше (dbo.ProcessedEvents,
    /// стовпці PriceSyncedAt / TitleSyncedAt). Виконуються лише пакети schema.sql з позначкою «Лаб. 08 (оновлення схеми)» —
    /// вони ідемпотентні (IF OBJECT_ID / COL_LENGTH … IS NULL).
    /// Джерело схеми одне — db/p1/schema.sql.
    /// </summary>
    private async Task EnsureTablesAddedLaterAsync(SqlConnection connection, CancellationToken ct)
    {
        foreach (var batch in GoSeparator().Split(ReadScript(Scripts[0]))
                     .Where(b => b.Contains(UpgradeMarker, StringComparison.Ordinal)))
        {
            await using var command = new SqlCommand(batch, connection) { CommandTimeout = 60 };
            await command.ExecuteNonQueryAsync(ct);
        }
        logger.LogInformation("Оновлення схеми Лаб. 08 застосовано: dbo.ProcessedEvents, Screenings.PriceSyncedAt / TitleSyncedAt");
    }

    /// <summary>
    /// Лаб. 10: локально базу створює Aspire (sql.AddDatabase), а в Kubernetes (aspirate) SQL Server стартує без неї.
    /// Тому, якщо бази з рядка підключення ще немає, вона створюється через master.
    /// </summary>
    private async Task EnsureDatabaseExistsAsync(CancellationToken ct)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        var database = builder.InitialCatalog;
        if (string.IsNullOrEmpty(database)) return;
        builder.InitialCatalog = "master";
        await using var master = new SqlConnection(builder.ConnectionString);
        await master.OpenAsync(ct);
        await using var command = new SqlCommand(
            "IF DB_ID(@name) IS NULL BEGIN DECLARE @sql nvarchar(400) = N'CREATE DATABASE ' + QUOTENAME(@name); EXEC (@sql); SELECT 1; END ELSE SELECT 0;",
            master);
        command.Parameters.AddWithValue("@name", database);
        if (await command.ExecuteScalarAsync(ct) is 1)
            logger.LogWarning("Бази {Database} не було — створено", database);
    }

    private const string UpgradeMarker = "Лаб. 08 (оновлення схеми)";

    private static string ReadScript(string name)
    {
        var assembly = typeof(DatabaseBootstrapper).Assembly;
        using var stream = assembly.GetManifestResourceStream($"Scripts.{name}")
            ?? throw new InvalidOperationException($"Вбудований скрипт {name} не знайдено");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    // Пакети T-SQL розділені рядком «GO» (як у sqlcmd / SSMS)
    [GeneratedRegex(@"^\s*GO\s*;?\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex GoSeparator();
}
