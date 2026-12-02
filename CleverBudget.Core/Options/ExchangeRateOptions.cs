namespace CleverBudget.Core.Options;

/// <summary>Provedor de cotações: Frankfurter (gratuito, sem chave, uso comercial permitido e cache incentivado).</summary>
public sealed class ExchangeRateOptions
{
    public const string SectionName = "ExchangeRates";

    public string BaseUrl { get; set; } = "https://api.frankfurter.dev/v2/";
}
