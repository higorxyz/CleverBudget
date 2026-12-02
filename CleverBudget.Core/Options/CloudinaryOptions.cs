namespace CleverBudget.Core.Options;

/// <summary>Configuração do upload de imagens via Cloudinary (plano gratuito).</summary>
public sealed class CloudinaryOptions
{
    public const string SectionName = "Cloudinary";

    public string CloudName { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string ApiSecret { get; set; } = string.Empty;

    /// <summary>
    /// Moderação automática (ex.: <c>aws_rek</c>). É um add-on do Cloudinary com cota própria;
    /// fica vazio por padrão para não depender de recursos pagos.
    /// </summary>
    public string? Moderation { get; set; }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(CloudName)
        && !string.IsNullOrWhiteSpace(ApiKey)
        && !string.IsNullOrWhiteSpace(ApiSecret);
}
