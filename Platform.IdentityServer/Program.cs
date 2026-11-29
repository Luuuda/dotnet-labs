using System.Text;
using Platform.IdentityServer;

Console.OutputEncoding = Encoding.UTF8;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();   // Serilog, OpenTelemetry, health checks (Platform.ServiceDefaults)

var app = builder
    .ConfigureServices()
    .ConfigurePipeline();

// Міграції трьох контекстів, clients / resources / scopes з Config.cs, тестові користувачі alice і bob
await app.RunWithRetryAsync("Міграції й сідінг IdentityServer", () => SeedData.EnsureSeedDataAsync(app));   // Лаб. 10

app.Run();

/// <summary>Для інструментів EF (dotnet ef migrations) і тестів.</summary>
public partial class Program;
