using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using CleverBudget.Core.DTOs;
using CleverBudget.Core.Entities;
using CleverBudget.Core.Exceptions;
using CleverBudget.Core.Interfaces;
using CleverBudget.Core.Money;
using CleverBudget.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace CleverBudget.Infrastructure.Services;

/// <summary>
/// Cotações via Frankfurter v2 (https://frankfurter.dev). Cada par/data consultado é guardado no banco,
/// então a mesma cotação nunca é buscada duas vezes.
/// </summary>
public class ExchangeRateService : IExchangeRateService
{
    private const string CurrenciesCacheKey = "exchange-rates:currencies";
    private static readonly TimeSpan CurrenciesCacheDuration = TimeSpan.FromHours(24);

    private readonly HttpClient _httpClient;
    private readonly AppDbContext _context;
    private readonly IMemoryCache _cache;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ExchangeRateService> _logger;

    public ExchangeRateService(
        HttpClient httpClient,
        AppDbContext context,
        IMemoryCache cache,
        TimeProvider timeProvider,
        ILogger<ExchangeRateService> logger)
    {
        _httpClient = httpClient;
        _context = context;
        _cache = cache;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<decimal> GetRateAsync(string from, string to, DateTime date, CancellationToken cancellationToken = default)
    {
        from = Currencies.Normalize(from);
        to = Currencies.Normalize(to);
        if (from == to)
        {
            return 1m;
        }

        var today = _timeProvider.GetUtcNow().UtcDateTime.Date;
        var day = DateTime.SpecifyKind(date.Date > today ? today : date.Date, DateTimeKind.Utc);

        var cached = await _context.CurrencyRates
            .Where(r => r.Date == day && r.BaseCurrency == from && r.QuoteCurrency == to)
            .Select(r => (decimal?)r.Rate)
            .FirstOrDefaultAsync(cancellationToken);

        if (cached.HasValue)
        {
            return cached.Value;
        }

        var quote = await FetchAsync(from, to, day, cancellationToken);

        var entry = _context.CurrencyRates.Add(new CurrencyRate
        {
            Date = day,
            BaseCurrency = from,
            QuoteCurrency = to,
            Rate = quote.Rate,
            EffectiveDate = DateTime.SpecifyKind(quote.Date.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc),
            FetchedAt = _timeProvider.GetUtcNow().UtcDateTime
        });

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            // Sem isto a entidade continuaria no contexto e faria falhar o próximo SaveChanges da requisição.
            entry.State = EntityState.Detached;
            // Outra requisição gravou a mesma cotação ao mesmo tempo: o valor é o mesmo, segue o jogo.
            _logger.LogDebug(ex, "Cotação {From}->{To} em {Date} já estava em cache.", from, to, day);
        }

        return quote.Rate;
    }

    public async Task<IReadOnlyList<CurrencyDto>> GetSupportedCurrenciesAsync(CancellationToken cancellationToken = default)
    {
        if (_cache.TryGetValue(CurrenciesCacheKey, out IReadOnlyList<CurrencyDto>? cachedList) && cachedList is not null)
        {
            return cachedList;
        }

        try
        {
            var currencies = await _httpClient.GetFromJsonAsync<List<FrankfurterCurrency>>("currencies", cancellationToken) ?? new();
            var list = currencies
                .Where(c => c.Type == "currency" && Currencies.IsWellFormed(c.IsoCode))
                .Select(c => new CurrencyDto
                {
                    Code = c.IsoCode.ToUpperInvariant(),
                    Name = c.Name,
                    Symbol = Currencies.SymbolFor(c.IsoCode)
                })
                .OrderBy(c => c.Code)
                .ToList();

            if (list.Count > 0)
            {
                _cache.Set(CurrenciesCacheKey, (IReadOnlyList<CurrencyDto>)list, CurrenciesCacheDuration);
                return list;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            _logger.LogWarning(ex, "Lista de moedas indisponível no provedor; usando a lista padrão.");
        }

        return Currencies.Fallback
            .Select(code => new CurrencyDto { Code = code, Name = code, Symbol = Currencies.SymbolFor(code) })
            .OrderBy(c => c.Code)
            .ToList();
    }

    public async Task<bool> IsSupportedAsync(string currency, CancellationToken cancellationToken = default)
    {
        if (!Currencies.IsWellFormed(currency))
        {
            return false;
        }

        var normalized = Currencies.Normalize(currency);
        if (normalized == Currencies.Default)
        {
            return true;
        }

        var supported = await GetSupportedCurrenciesAsync(cancellationToken);
        return supported.Any(c => c.Code == normalized);
    }

    private async Task<FrankfurterRate> FetchAsync(string from, string to, DateTime day, CancellationToken cancellationToken)
    {
        var path = $"rate/{from.ToLowerInvariant()}/{to.ToLowerInvariant()}";
        var dated = $"{path}?date={day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

        try
        {
            using var response = await _httpClient.GetAsync(dated, cancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                // Sem dado para a data (ex.: hoje antes da publicação): usa a cotação mais recente.
                using var latest = await _httpClient.GetAsync(path, cancellationToken);
                return await ReadRateAsync(latest, from, to, cancellationToken);
            }

            if (response.StatusCode == HttpStatusCode.UnprocessableEntity)
            {
                throw new UnsupportedCurrencyException(from == Currencies.Default ? to : from);
            }

            return await ReadRateAsync(response, from, to, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            _logger.LogWarning(ex, "Falha ao consultar a cotação {From}->{To} em {Date}.", from, to, day);
            throw new ExchangeRateUnavailableException(from, to, ex);
        }
    }

    private static async Task<FrankfurterRate> ReadRateAsync(HttpResponseMessage response, string from, string to, CancellationToken cancellationToken)
    {
        if (response.StatusCode == HttpStatusCode.UnprocessableEntity)
        {
            throw new UnsupportedCurrencyException(from == Currencies.Default ? to : from);
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new ExchangeRateUnavailableException(from, to);
        }

        var rate = await response.Content.ReadFromJsonAsync<FrankfurterRate>(cancellationToken);
        if (rate is null || rate.Rate <= 0)
        {
            throw new ExchangeRateUnavailableException(from, to);
        }

        return rate;
    }

    private sealed record FrankfurterRate(
        [property: JsonPropertyName("date")] DateOnly Date,
        [property: JsonPropertyName("base")] string Base,
        [property: JsonPropertyName("quote")] string Quote,
        [property: JsonPropertyName("rate")] decimal Rate);

    private sealed record FrankfurterCurrency(
        [property: JsonPropertyName("iso_code")] string IsoCode,
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("type")] string Type);
}
