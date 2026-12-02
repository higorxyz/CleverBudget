using CleverBudget.Tests.TestDoubles;
using CleverBudget.Core.Interfaces;
using CleverBudget.Infrastructure.Data;
using CleverBudget.Infrastructure.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Moq;

namespace CleverBudget.Tests.Integration;

/// <summary>
/// Sobe a API real em memória, trocando o PostgreSQL por EF InMemory e desligando
/// integrações externas e serviços em background.
/// </summary>
public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    public const string AdminEmail = "admin@cleverbudget.test";

    private readonly string _databaseName = $"CleverBudgetTests_{Guid.NewGuid()}";

    public Mock<IEmailService> EmailServiceMock { get; } = new();

    public FakeExchangeRateService ExchangeRates { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");

        builder.UseSetting("JwtSettings:SecretKey", "integration-tests-secret-key-with-at-least-32-chars");
        builder.UseSetting("Database:MigrateOnStartup", "false");
        builder.UseSetting("RateLimiting:Enabled", "false");
        builder.UseSetting("BackupSettings:EnableAutomaticBackups", "false");
        builder.UseSetting("Admin:Emails", AdminEmail);

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IHostedService>();

            // EF Core 9 acumula a configuração do provider: é preciso remover a do Npgsql antes de usar InMemory.
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.AddDbContext<AppDbContext>(options => options.UseInMemoryDatabase(_databaseName));

            EmailServiceMock
                .Setup(e => e.SendWelcomeEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>()))
                .ReturnsAsync(true);
            services.RemoveAll<IEmailService>();
            services.AddSingleton(EmailServiceMock.Object);

            // Cotações falsas: os testes nunca chamam o provedor real.
            services.RemoveAll<IExchangeRateService>();
            services.AddSingleton<IExchangeRateService>(ExchangeRates);

            // Tarefas em background rodam na hora: os testes conseguem ver os e-mails "enviados".
            services.RemoveAll<IBackgroundJobQueue>();
            services.AddSingleton<IBackgroundJobQueue>(sp => new InlineBackgroundJobQueue(sp.GetRequiredService<IServiceScopeFactory>()));
        });
    }

    private sealed class InlineBackgroundJobQueue : IBackgroundJobQueue
    {
        private readonly IServiceScopeFactory _scopeFactory;

        public InlineBackgroundJobQueue(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

        public void Enqueue(string description, Func<IServiceProvider, CancellationToken, Task> job)
        {
            using var scope = _scopeFactory.CreateScope();
            job(scope.ServiceProvider, CancellationToken.None).GetAwaiter().GetResult();
        }
    }
}
