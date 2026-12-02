using CleverBudget.Core.DTOs;

namespace CleverBudget.Core.Interfaces;

public interface IExchangeRateService
{
    /// <summary>
    /// Quanto 1 unidade de <paramref name="from"/> vale em <paramref name="to"/> na data informada.
    /// Datas futuras usam a cotação mais recente. Lança ExchangeRateUnavailableException se o provedor falhar.
    /// </summary>
    Task<decimal> GetRateAsync(string from, string to, DateTime date, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CurrencyDto>> GetSupportedCurrenciesAsync(CancellationToken cancellationToken = default);

    Task<bool> IsSupportedAsync(string currency, CancellationToken cancellationToken = default);
}
