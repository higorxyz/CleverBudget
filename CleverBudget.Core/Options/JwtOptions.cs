namespace CleverBudget.Core.Options;

public sealed class JwtOptions
{
    public const string SectionName = "JwtSettings";

    /// <summary>Tamanho mínimo exigido para a chave HMAC-SHA256 (256 bits).</summary>
    public const int MinimumSecretKeyLength = 32;

    public string SecretKey { get; set; } = string.Empty;
    public string Issuer { get; set; } = "CleverBudget";
    public string Audience { get; set; } = "CleverBudgetUsers";
    /// <summary>Validade do token de acesso. Curta porque o refresh token renova a sessão.</summary>
    public int ExpirationMinutes { get; set; } = 15;

    /// <summary>Validade do refresh token (sessão), renovada a cada uso.</summary>
    public int RefreshTokenDays { get; set; } = 30;
}
