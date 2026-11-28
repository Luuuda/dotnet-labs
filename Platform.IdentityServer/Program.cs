using System.Text;
using Platform.IdentityServer;

Console.OutputEncoding = Encoding.UTF8;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();   // Serilog, OpenTelemetry, health checks (Platform.ServiceDefaults)

var app = builder
    .ConfigureServices()
    .ConfigurePipeline();

// Міграції трьох контекстів, clients / resources / scopes з Config.cs, тестові користувачі alice і bob
await SeedData.EnsureSeedDataAsync(app);

app.Run();

/// <summary>Для інструментів EF (dotnet ef migrations) і тестів.</summary>
public partial class Program;
