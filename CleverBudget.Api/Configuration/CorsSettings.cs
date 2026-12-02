namespace CleverBudget.Api.Configuration;

public sealed class CorsSettings
{
    public const string SectionName = "Cors";
    public const string PolicyName = "Default";

    /// <summary>
    /// Origens permitidas, separadas por vírgula (ex.: <c>https://app.exemplo.com,http://localhost:5173</c>).
    /// Vazio libera qualquer origem — aceitável aqui porque a API usa token Bearer, não cookies.
    /// </summary>
    public string AllowedOrigins { get; set; } = string.Empty;

    public string[] GetOrigins() =>
        AllowedOrigins.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
