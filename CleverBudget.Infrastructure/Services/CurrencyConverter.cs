using CleverBudget.Core.Exceptions;
using CleverBudget.Core.Interfaces;
using CleverBudget.Core.Money;

namespace CleverBudget.Infrastructure.Services;

/// <summary>Resultado da conversão de um valor para a moeda principal do usuário.</summary>
public sealed record ConvertedAmount(string Currency, decimal OriginalAmount, decimal ExchangeRate, decimal BaseAmount);

/// <summary>
/// Converte valores lançados em qualquer moeda para a moeda principal do usuário.
/// A cotação pode vir do provedor ou ser informada manualmente.
/// </summary>
public sealed class CurrencyConverter
{
    private readonly IExchangeRateService _exchangeRates;

    public CurrencyConverter(IExchangeRateService exchangeRates)
    {
        _exchangeRates = exchangeRates;
    }

    public async Task<ConvertedAmount> ConvertAsync(
        string baseCurrency,
        string? currency,
        decimal amount,
        DateTime date,
        decimal? manualRate = null,
        CancellationToken cancellationToken = default)
    {
        var target = Currencies.Normalize(baseCurrency);
        var source = string.IsNullOrWhiteSpace(currency) ? target : Currencies.Normalize(currency);

        if (source == target)
        {
            return new ConvertedAmount(source, amount, 1m, amount);
        }

        if (!await _exchangeRates.IsSupportedAsync(source, cancellationToken))
        {
            throw new UnsupportedCurrencyException(source);
        }

        var rate = manualRate is > 0
            ? manualRate.Value
            : await _exchangeRates.GetRateAsync(source, target, date, cancellationToken);

        return new ConvertedAmount(source, amount, rate, Math.Round(amount * rate, 2, MidpointRounding.AwayFromZero));
    }
}
