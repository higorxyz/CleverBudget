namespace CleverBudget.Core.Entities;

/// <summary>Cotação já consultada no provedor, guardada para não repetir chamadas externas.</summary>
public class CurrencyRate
{
    public int Id { get; set; }

    /// <summary>Data para a qual a cotação foi pedida.</summary>
    public DateTime Date { get; set; }

    public string BaseCurrency { get; set; } = string.Empty;
    public string QuoteCurrency { get; set; } = string.Empty;

    /// <summary>Quanto 1 unidade de <see cref="BaseCurrency"/> vale em <see cref="QuoteCurrency"/>.</summary>
    public decimal Rate { get; set; }

    /// <summary>Data de referência informada pelo provedor (pode ser o último dia útil anterior).</summary>
    public DateTime EffectiveDate { get; set; }

    public DateTime FetchedAt { get; set; }
}
