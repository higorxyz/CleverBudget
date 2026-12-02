using CleverBudget.Core.Entities;
using CleverBudget.Core.Options;
using CleverBudget.Infrastructure.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CleverBudget.Api.Configuration;

public static class DatabaseExtensions
{
    public static IServiceCollection AddCleverBudgetDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<DatabaseSettings>(configuration.GetSection(DatabaseSettings.SectionName));

        // A connection string é resolvida só quando o DbContext é criado: assim os testes
        // podem trocar o provider sem precisar de uma connection string real.
        services.AddDbContext<AppDbContext>(options =>
        {
            var connectionString = DatabaseConnectionResolver.Resolve(configuration)
                ?? throw new InvalidOperationException(
                    "Banco de dados não configurado. Defina DATABASE_URL (ex.: a connection string do Neon) " +
                    "ou ConnectionStrings__DefaultConnection. Para desenvolvimento local, rode 'docker compose up -d'.");

            options.UseNpgsql(connectionString, npgsql => npgsql.CommandTimeout(60));
        });

        // Chaves do Data Protection (tokens do Identity) ficam no banco: o disco do Render Free é efêmero.
        services.AddDataProtection()
            .SetApplicationName("CleverBudget")
            .PersistKeysToDbContext<AppDbContext>();

        return services;
    }

    /// <summary>
    /// Aplica migrations pendentes (se habilitado) e garante o papel de administrador.
    /// Qualquer falha aqui interrompe a inicialização — é melhor não subir do que subir com o schema errado.
    /// </summary>
    public static async Task InitializeDatabaseAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("CleverBudget.Database");
        var settings = services.GetRequiredService<IOptions<DatabaseSettings>>().Value;
        var context = services.GetRequiredService<AppDbContext>();

        if (settings.MigrateOnStartup && context.Database.IsRelational())
        {
            var pending = (await context.Database.GetPendingMigrationsAsync()).ToList();
            if (pending.Count > 0)
            {
                logger.LogInformation("Aplicando {Count} migration(s): {Migrations}", pending.Count, string.Join(", ", pending));
                await context.Database.MigrateAsync();
            }

            logger.LogInformation("Banco de dados atualizado.");
        }

        await EnsureAdminRoleAsync(services, logger);
    }

    private static async Task EnsureAdminRoleAsync(IServiceProvider services, ILogger logger)
    {
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roleManager.RoleExistsAsync(AdminOptions.RoleName))
        {
            await roleManager.CreateAsync(new IdentityRole(AdminOptions.RoleName));
        }

        var adminEmails = services.GetRequiredService<IOptions<AdminOptions>>().Value.GetEmails();
        if (adminEmails.Count == 0)
        {
            logger.LogWarning("Nenhum administrador configurado (Admin__Emails); os endpoints de backup ficarão inacessíveis.");
            return;
        }

        var userManager = services.GetRequiredService<UserManager<User>>();
        foreach (var email in adminEmails)
        {
            var user = await userManager.FindByEmailAsync(email);
            if (user is not null && !await userManager.IsInRoleAsync(user, AdminOptions.RoleName))
            {
                await userManager.AddToRoleAsync(user, AdminOptions.RoleName);
                logger.LogInformation("Papel {Role} concedido a uma conta configurada em Admin__Emails.", AdminOptions.RoleName);
            }
        }
    }
}
