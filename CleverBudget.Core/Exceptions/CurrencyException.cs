namespace CleverBudget.Core.Exceptions;

/// <summary>Moeda não suportada pelo provedor de cotações. A API responde 400.</summary>
public sealed class UnsupportedCurrencyException(string currency)
    : Exception($"A moeda '{currency}' não é suportada.")
{
    public string Currency { get; } = currency;
}

/// <summary>
/// Cotação indisponível no momento (provedor fora do ar). A API responde 503; o cliente pode
/// informar a cotação manualmente no campo exchangeRate.
/// </summary>
public sealed class ExchangeRateUnavailableException(string from, string to, Exception? inner = null)
    : Exception($"Não foi possível obter a cotação {from}→{to} agora. Tente novamente em instantes ou informe a cotação manualmente.", inner);

/// <summary>Regra de negócio violada ao mudar a moeda principal. A API responde 409.</summary>
public sealed class BaseCurrencyLockedException()
    : Exception("A moeda principal só pode ser alterada enquanto a conta não tiver transações, recorrências, orçamentos ou metas.");
