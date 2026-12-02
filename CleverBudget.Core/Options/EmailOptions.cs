namespace CleverBudget.Core.Options;

/// <summary>Configuração do envio de e-mails transacionais via Brevo (plano gratuito: 300 e-mails/dia).</summary>
public sealed class EmailOptions
{
    public const string SectionName = "Brevo";

    public string ApiKey { get; set; } = string.Empty;
    public string FromEmail { get; set; } = "noreply@cleverbudget.com";
    public string FromName { get; set; } = "CleverBudget";

    /// <summary>URL pública do app (botões dos e-mails). Vazio oculta os botões.</summary>
    public string AppUrl { get; set; } = string.Empty;

    /// <summary>E-mail de suporte exibido no rodapé. Vazio oculta a linha.</summary>
    public string SupportEmail { get; set; } = string.Empty;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);
}
