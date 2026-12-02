using Microsoft.Extensions.Configuration;
using Npgsql;

namespace CleverBudget.Infrastructure.Data;

/// <summary>
/// Resolve a connection string do PostgreSQL a partir das fontes suportadas, em ordem de prioridade:
/// <list type="number">
///   <item><c>DATABASE_URL</c> (padrão do Neon/Render/Heroku) — sobrepõe o valor dos arquivos appsettings</item>
///   <item><c>ConnectionStrings:DefaultConnection</c> (env: <c>ConnectionStrings__DefaultConnection</c>)</item>
///   <item>Variáveis <c>PGHOST</c>, <c>PGPORT</c>, <c>PGDATABASE</c>, <c>PGUSER</c>, <c>PGPASSWORD</c></item>
/// </list>
/// Cada valor pode estar no formato URL (<c>postgres://user:pass@host:port/db?sslmode=require</c>)
/// ou no formato chave=valor do Npgsql (<c>Host=...;Database=...</c>).
/// </summary>
public static class DatabaseConnectionResolver
{
    public static string? Resolve(IConfiguration configuration)
    {
        var candidate = FirstNonEmpty(
            configuration["DATABASE_URL"],
            configuration.GetConnectionString("DefaultConnection"));

        if (candidate is not null)
        {
            return Normalize(candidate);
        }

        return FromPgVariables(
            configuration["PGHOST"],
            configuration["PGPORT"],
            configuration["PGDATABASE"],
            configuration["PGUSER"],
            configuration["PGPASSWORD"]);
    }

    /// <summary>
    /// Converte qualquer formato aceito para a connection string do Npgsql.
    /// </summary>
    public static string Normalize(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        value = value.Trim();

        return IsUrl(value) ? FromUrl(value) : new NpgsqlConnectionStringBuilder(value).ConnectionString;
    }

    private static bool IsUrl(string value) =>
        value.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)
        || value.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase);

    private static string FromUrl(string url)
    {
        var uri = new Uri(url);

        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.IsDefaultPort || uri.Port <= 0 ? 5432 : uri.Port,
            Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'))
        };

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            var separator = uri.UserInfo.IndexOf(':');
            if (separator >= 0)
            {
                builder.Username = Uri.UnescapeDataString(uri.UserInfo[..separator]);
                builder.Password = Uri.UnescapeDataString(uri.UserInfo[(separator + 1)..]);
            }
            else
            {
                builder.Username = Uri.UnescapeDataString(uri.UserInfo);
            }
        }

        var query = ParseQuery(uri.Query);

        builder.SslMode = query.TryGetValue("sslmode", out var sslMode)
            ? ParseSslMode(sslMode)
            : IsLocalHost(uri.Host) ? SslMode.Disable : SslMode.Require;

        if (query.TryGetValue("channel_binding", out var channelBinding)
            && Enum.TryParse<ChannelBinding>(channelBinding, ignoreCase: true, out var parsedBinding))
        {
            builder.ChannelBinding = parsedBinding;
        }

        return builder.ConnectionString;
    }

    private static string? FromPgVariables(string? host, string? port, string? database, string? user, string? password)
    {
        if (string.IsNullOrWhiteSpace(host)
            || string.IsNullOrWhiteSpace(database)
            || string.IsNullOrWhiteSpace(user))
        {
            return null;
        }

        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = host,
            Port = int.TryParse(port, out var parsedPort) ? parsedPort : 5432,
            Database = database,
            Username = user,
            Password = password,
            SslMode = IsLocalHost(host) ? SslMode.Disable : SslMode.Require
        };

        return builder.ConnectionString;
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }

            result[Uri.UnescapeDataString(pair[..separator])] = Uri.UnescapeDataString(pair[(separator + 1)..]);
        }

        return result;
    }

    private static SslMode ParseSslMode(string value) => value.ToLowerInvariant() switch
    {
        "disable" => SslMode.Disable,
        "allow" => SslMode.Allow,
        "prefer" => SslMode.Prefer,
        "require" => SslMode.Require,
        "verify-ca" => SslMode.VerifyCA,
        "verify-full" => SslMode.VerifyFull,
        _ => SslMode.Require
    };

    private static bool IsLocalHost(string host) =>
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
        || host == "127.0.0.1"
        || host == "::1"
        || host.Equals("postgres", StringComparison.OrdinalIgnoreCase);

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
}
