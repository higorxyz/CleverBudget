using System.Net;
using CleverBudget.Core.Exceptions;
using CleverBudget.Core.Money;
using CleverBudget.Infrastructure.Data;
using CleverBudget.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace CleverBudget.Tests.Services;

public class ExchangeRateServiceTests : IDisposable
{
    private readonly AppDbContext _context;
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero));
    private readonly StubHandler _handler = new();
    private readonly ExchangeRateService _service;

    public ExchangeRateServiceTests()
    {
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _service = new ExchangeRateService(
            new HttpClient(_handler) { BaseAddress = new Uri("https://api.frankfurter.dev/v2/") },
            _context,
            new MemoryCache(new MemoryCacheOptions()),
            _time,
            NullLogger<ExchangeRateService>.Instance);
    }

    [Fact]
    public async Task SameCurrency_ReturnsOneWithoutCallingProvider()
    {
        Assert.Equal(1m, await _service.GetRateAsync("brl", "BRL", DateTime.UtcNow));
        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task FetchesFromProviderAndCachesInDatabase()
    {
        _handler.Respond("rate/usd/brl?date=2026-11-13", HttpStatusCode.OK, """{"date":"2026-11-13","base":"USD","quote":"BRL","rate":5.4321}""");

        var first = await _service.GetRateAsync("USD", "BRL", new DateTime(2026, 11, 13));
        var second = await _service.GetRateAsync("usd", "brl", new DateTime(2026, 11, 13, 18, 0, 0));

        Assert.Equal(5.4321m, first);
        Assert.Equal(5.4321m, second);
        Assert.Single(_handler.Requests);
        var stored = await _context.CurrencyRates.SingleAsync();
        Assert.Equal("USD", stored.BaseCurrency);
        Assert.Equal("BRL", stored.QuoteCurrency);
    }

    [Fact]
    public async Task WeekendDate_StoresProviderEffectiveDate()
    {
        _handler.Respond("rate/eur/brl?date=2026-11-15", HttpStatusCode.OK, """{"date":"2026-11-13","base":"EUR","quote":"BRL","rate":6.1}""");

        await _service.GetRateAsync("EUR", "BRL", new DateTime(2026, 11, 15));

        var stored = await _context.CurrencyRates.SingleAsync();
        Assert.Equal(new DateTime(2026, 11, 15), stored.Date);
        Assert.Equal(new DateTime(2026, 11, 13), stored.EffectiveDate);
    }

    [Fact]
    public async Task FutureDate_IsClampedToToday()
    {
        _handler.Respond("rate/usd/brl?date=2026-11-20", HttpStatusCode.OK, """{"date":"2026-11-20","base":"USD","quote":"BRL","rate":5.5}""");

        var rate = await _service.GetRateAsync("USD", "BRL", new DateTime(2027, 1, 10));

        Assert.Equal(5.5m, rate);
    }

    [Fact]
    public async Task NoDataForDate_FallsBackToLatest()
    {
        _handler.Respond("rate/usd/brl?date=2026-11-20", HttpStatusCode.NotFound, """{"message":"not found"}""");
        _handler.Respond("rate/usd/brl", HttpStatusCode.OK, """{"date":"2026-11-19","base":"USD","quote":"BRL","rate":5.49}""");

        Assert.Equal(5.49m, await _service.GetRateAsync("USD", "BRL", new DateTime(2026, 11, 20)));
    }

    [Fact]
    public async Task InvalidCurrency_ThrowsUnsupported()
    {
        _handler.Respond("rate/xyz/brl?date=2026-11-13", HttpStatusCode.UnprocessableEntity, """{"status":422,"message":"invalid currency: XYZ"}""");

        var ex = await Assert.ThrowsAsync<UnsupportedCurrencyException>(() => _service.GetRateAsync("XYZ", "BRL", new DateTime(2026, 11, 13)));
        Assert.Equal("XYZ", ex.Currency);
    }

    [Fact]
    public async Task NetworkFailure_ThrowsUnavailable()
    {
        _handler.FailWith(new HttpRequestException("offline"));

        await Assert.ThrowsAsync<ExchangeRateUnavailableException>(() => _service.GetRateAsync("USD", "BRL", new DateTime(2026, 11, 13)));
    }

    [Fact]
    public async Task SupportedCurrencies_ComeFromProviderAndIgnoreNonCurrencies()
    {
        _handler.Respond("currencies", HttpStatusCode.OK, """
            [
              {"iso_code":"BRL","iso_numeric":"986","name":"Brazilian Real","symbol":"R$","type":"currency","start_date":"1994-07-01","end_date":null},
              {"iso_code":"USD","iso_numeric":"840","name":"United States Dollar","symbol":"$","type":"currency","start_date":"1999-01-04","end_date":null},
              {"iso_code":"XAU","iso_numeric":null,"name":"Gold","symbol":null,"type":"metal","start_date":null,"end_date":null}
            ]
            """);

        var list = await _service.GetSupportedCurrenciesAsync();
        await _service.GetSupportedCurrenciesAsync();

        Assert.Equal(["BRL", "USD"], list.Select(c => c.Code));
        Assert.Equal("US$", list.Single(c => c.Code == "USD").Symbol);
        Assert.Single(_handler.Requests); // segunda chamada vem do cache em memória
        Assert.True(await _service.IsSupportedAsync("usd"));
        Assert.False(await _service.IsSupportedAsync("XAU"));
        Assert.False(await _service.IsSupportedAsync("US"));
    }

    [Fact]
    public async Task SupportedCurrencies_FallBackToDefaultListWhenProviderIsDown()
    {
        _handler.FailWith(new HttpRequestException("offline"));

        var list = await _service.GetSupportedCurrenciesAsync();

        Assert.Equal(Currencies.Fallback.Count, list.Count);
        Assert.Contains(list, c => c.Code == "EUR");
    }

    public void Dispose() => _context.Dispose();

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, (HttpStatusCode Status, string Body)> _responses = new();
        private Exception? _failure;

        public List<string> Requests { get; } = new();

        public void Respond(string pathAndQuery, HttpStatusCode status, string body) => _responses[pathAndQuery] = (status, body);

        public void FailWith(Exception exception) => _failure = exception;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (_failure is not null)
            {
                throw _failure;
            }

            var key = request.RequestUri!.PathAndQuery.Replace("/v2/", string.Empty).TrimStart('/');
            Requests.Add(key);

            return Task.FromResult(_responses.TryGetValue(key, out var response)
                ? new HttpResponseMessage(response.Status) { Content = new StringContent(response.Body, System.Text.Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"message":"unexpected"}""") });
        }
    }
}
