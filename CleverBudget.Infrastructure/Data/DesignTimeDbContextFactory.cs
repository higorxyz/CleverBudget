using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace CleverBudget.Infrastructure.Data;

/// <summary>
/// Usado pelas ferramentas do EF Core (<c>dotnet ef migrations add</c>, <c>database update</c>).
/// Sem configuração, aponta para o PostgreSQL local do <c>docker-compose.yml</c>.
/// </summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public const string LocalDevelopmentConnection =
        "Host=localhost;Port=5432;Database=cleverbudget;Username=postgres;Password=postgres";

    public AppDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder()
            .AddEnvironmentVariables()
            .Build();

        var connectionString = DatabaseConnectionResolver.Resolve(configuration) ?? LocalDevelopmentConnection;

        var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
        optionsBuilder.UseNpgsql(connectionString);

        return new AppDbContext(optionsBuilder.Options);
    }
}
