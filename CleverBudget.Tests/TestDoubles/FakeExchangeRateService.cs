using CleverBudget.Core.DTOs;
using CleverBudget.Core.Exceptions;
using CleverBudget.Core.Interfaces;
using CleverBudget.Core.Money;

namespace CleverBudget.Tests.TestDoubles;

/// <summary>Cotações fixas e controláveis: nenhum teste depende da internet.</summary>
public sealed class FakeExchangeRateService : IExchangeRateService
{
    private readonly Dictionary<(string From, string To, DateTime Date), decimal> _datedRates = new();
    private readonly Dictionary<(string From, string To), decimal> _rates = new()
    {
        [("USD", "BRL")] = 5m,
        [("EUR", "BRL")] = 6m,
        [("BRL", "USD")] = 0.2m
    };

    public HashSet<string> Supported { get; } = new(StringComparer.OrdinalIgnoreCase) { "BRL", "USD", "EUR" };

    public bool Unavailable { get; set; }

    public List<(string From, string To, DateTime Date)> Calls { get; } = new();

    public void SetRate(string from, string to, decimal rate, DateTime? date = null)
    {
        if (date.HasValue)
        {
            _datedRates[(from, to, date.Value.Date)] = rate;
        }
        else
        {
            _rates[(from, to)] = rate;
        }
    }

    public Task<decimal> GetRateAsync(string from, string to, DateTime date, CancellationToken cancellationToken = default)
    {
        from = Currencies.Normalize(from);
        to = Currencies.Normalize(to);
        Calls.Add((from, to, date.Date));

        if (from == to)
        {
            return Task.FromResult(1m);
        }

        if (Unavailable)
        {
            throw new ExchangeRateUnavailableException(from, to);
        }

        if (_datedRates.TryGetValue((from, to, date.Date), out var dated))
        {
            return Task.FromResult(dated);
        }

        return _rates.TryGetValue((from, to), out var rate)
            ? Task.FromResult(rate)
            : throw new UnsupportedCurrencyException(from);
    }

    public Task<IReadOnlyList<CurrencyDto>> GetSupportedCurrenciesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CurrencyDto>>(Supported.Select(c => new CurrencyDto { Code = c, Name = c, Symbol = Currencies.SymbolFor(c) }).ToList());

    public Task<bool> IsSupportedAsync(string currency, CancellationToken cancellationToken = default) =>
        Task.FromResult(Currencies.IsWellFormed(currency) && Supported.Contains(currency));
}
