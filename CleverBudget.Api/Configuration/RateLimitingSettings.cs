namespace CleverBudget.Api.Configuration;

/// <summary>Limites de requisição por IP (rate limiter nativo do ASP.NET Core).</summary>
public sealed class RateLimitingSettings
{
    public const string SectionName = "RateLimiting";
    public const string AuthPolicy = "auth";

    public bool Enabled { get; set; } = true;

    /// <summary>Requisições por minuto, por IP, em qualquer endpoint.</summary>
    public int GlobalPermitPerMinute { get; set; } = 100;

    /// <summary>Tentativas de login/registro por IP dentro de <see cref="AuthWindowMinutes"/>.</summary>
    public int AuthPermitLimit { get; set; } = 10;

    public int AuthWindowMinutes { get; set; } = 15;
}
