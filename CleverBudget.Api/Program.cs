using CleverBudget.Api.Configuration;
using CleverBudget.Core.Options;
using Microsoft.Extensions.Options;
using QuestPDF.Infrastructure;
using Serilog;

// QuestPDF Community: gratuita para pessoas físicas e empresas com receita anual < US$ 1 milhão.
QuestPDF.Settings.License = LicenseType.Community;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    LoadDotEnvForLocalDevelopment();

    var builder = WebApplication.CreateBuilder(args);

    // Render (e similares) informam a porta pela variável PORT.
    var port = Environment.GetEnvironmentVariable("PORT");
    if (!string.IsNullOrWhiteSpace(port))
    {
        builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
    }

    builder.Host.UseSerilog((context, services, logger) => logger
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext());

    builder.Services
        .AddCleverBudgetDatabase(builder.Configuration)
        .AddCleverBudgetSecurity(builder.Configuration, builder.Environment)
        .AddCleverBudgetRateLimiting(builder.Configuration)
        .AddCleverBudgetServices(builder.Configuration)
        .AddCleverBudgetApi(builder.Configuration);

    var app = builder.Build();

    // Valida a configuração obrigatória antes de tocar no banco: erro claro já no primeiro deploy.
    _ = app.Services.GetRequiredService<IOptions<JwtOptions>>().Value;

    await app.InitializeDatabaseAsync();

    app.UseForwardedHeaders();
    app.UseExceptionHandler();
    app.UseStatusCodePages();

    app.UseSwaggerDocumentation();
    app.UseSerilogRequestLogging();
    app.UseCors(CorsSettings.PolicyName);
    app.UseRateLimiter();
    app.UseAuthentication();
    app.UseAuthorization();

    app.MapControllers();
    app.MapHealthEndpoints();

    Log.Information("CleverBudget API pronta ({Environment})", app.Environment.EnvironmentName);
    await app.RunAsync();
    return 0;
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    // Código de saída diferente de zero: a plataforma de deploy enxerga a falha e não marca o deploy como saudável.
    Log.Fatal(ex, "Falha fatal ao iniciar a aplicação");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}

// Em desenvolvimento, carrega o .env da raiz do repositório (sem sobrescrever variáveis já definidas).
static void LoadDotEnvForLocalDevelopment()
{
    var environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
        ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");

    if (string.Equals(environment, "Development", StringComparison.OrdinalIgnoreCase))
    {
        DotNetEnv.Env.NoClobber().TraversePath().Load();
    }
}

// Torna a classe Program acessível para os testes de integração (WebApplicationFactory).
public partial class Program;
