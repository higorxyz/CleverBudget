using CleverBudget.Infrastructure.Data;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace CleverBudget.Tests.Infrastructure;

public class DatabaseConnectionResolverTests
{
    [Fact]
    public void Normalize_NeonUrlWithoutPort_UsesDefaultPortAndQueryOptions()
    {
        // Formato copiado do painel do Neon: sem porta e com parâmetros na query string.
        const string url = "postgresql://neondb_owner:s3cr3t@ep-cool-name-123456.us-east-2.aws.neon.tech/neondb?sslmode=require&channel_binding=require";

        var builder = new NpgsqlConnectionStringBuilder(DatabaseConnectionResolver.Normalize(url));

        Assert.Equal("ep-cool-name-123456.us-east-2.aws.neon.tech", builder.Host);
        Assert.Equal(5432, builder.Port);
        Assert.Equal("neondb", builder.Database);
        Assert.Equal("neondb_owner", builder.Username);
        Assert.Equal("s3cr3t", builder.Password);
        Assert.Equal(SslMode.Require, builder.SslMode);
        Assert.Equal(ChannelBinding.Require, builder.ChannelBinding);
    }

    [Fact]
    public void Normalize_UrlWithPortAndEncodedPassword_DecodesCredentials()
    {
        const string url = "postgres://app%40user:p%40ss%3Aw0rd@db.example.com:6543/my%20db";

        var builder = new NpgsqlConnectionStringBuilder(DatabaseConnectionResolver.Normalize(url));

        Assert.Equal(6543, builder.Port);
        Assert.Equal("app@user", builder.Username);
        Assert.Equal("p@ss:w0rd", builder.Password);
        Assert.Equal("my db", builder.Database);
        Assert.Equal(SslMode.Require, builder.SslMode);
    }

    [Fact]
    public void Normalize_LocalhostUrlWithoutSslMode_DisablesSsl()
    {
        var builder = new NpgsqlConnectionStringBuilder(
            DatabaseConnectionResolver.Normalize("postgres://postgres:postgres@localhost/cleverbudget"));

        Assert.Equal(SslMode.Disable, builder.SslMode);
    }

    [Fact]
    public void Normalize_KeyValueFormat_IsPreserved()
    {
        var builder = new NpgsqlConnectionStringBuilder(
            DatabaseConnectionResolver.Normalize("Host=localhost;Port=5433;Database=app;Username=u;Password=p"));

        Assert.Equal("localhost", builder.Host);
        Assert.Equal(5433, builder.Port);
        Assert.Equal("app", builder.Database);
    }

    [Fact]
    public void Resolve_DatabaseUrlOverridesAppSettingsConnectionString()
    {
        // appsettings.Development.json aponta para o Postgres local; DATABASE_URL explícita deve vencer.
        var configuration = Build(new()
        {
            ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=a;Username=u;Password=p",
            ["DATABASE_URL"] = "postgres://u:p@neon-host/b"
        });

        var builder = new NpgsqlConnectionStringBuilder(DatabaseConnectionResolver.Resolve(configuration));

        Assert.Equal("neon-host", builder.Host);
    }

    [Fact]
    public void Resolve_FallsBackToConnectionString()
    {
        var configuration = Build(new() { ["ConnectionStrings:DefaultConnection"] = "Host=primary;Database=a;Username=u;Password=p" });

        var builder = new NpgsqlConnectionStringBuilder(DatabaseConnectionResolver.Resolve(configuration));

        Assert.Equal("primary", builder.Host);
    }

    [Fact]
    public void Resolve_FallsBackToPgVariables()
    {
        var configuration = Build(new()
        {
            ["PGHOST"] = "pg-host",
            ["PGPORT"] = "5544",
            ["PGDATABASE"] = "db",
            ["PGUSER"] = "user",
            ["PGPASSWORD"] = "pass"
        });

        var builder = new NpgsqlConnectionStringBuilder(DatabaseConnectionResolver.Resolve(configuration));

        Assert.Equal("pg-host", builder.Host);
        Assert.Equal(5544, builder.Port);
        Assert.Equal(SslMode.Require, builder.SslMode);
    }

    [Fact]
    public void Resolve_NothingConfigured_ReturnsNull()
    {
        Assert.Null(DatabaseConnectionResolver.Resolve(Build(new())));
    }

    private static IConfiguration Build(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();
}
