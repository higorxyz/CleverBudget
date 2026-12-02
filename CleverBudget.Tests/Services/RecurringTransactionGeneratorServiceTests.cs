using CleverBudget.Tests.TestDoubles;
using CleverBudget.Core.Interfaces;
using CleverBudget.Core.Entities;
using CleverBudget.Core.Enums;
using CleverBudget.Infrastructure.Data;
using CleverBudget.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace CleverBudget.Tests.Services;

public class RecurringTransactionGeneratorServiceTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly FakeExchangeRateService _rates = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 5, 9, 0, 0, TimeSpan.Zero));
    private readonly RecurringTransactionGeneratorService _generator;

    public RecurringTransactionGeneratorServiceTests()
    {
        var databaseName = Guid.NewGuid().ToString();
        _services = new ServiceCollection()
            .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(databaseName))
            .AddSingleton<IExchangeRateService>(_rates)
            .AddScoped<CurrencyConverter>()
            .BuildServiceProvider();

        _generator = new RecurringTransactionGeneratorService(
            _services.GetRequiredService<IServiceScopeFactory>(),
            _time,
            NullLogger<RecurringTransactionGeneratorService>.Instance);
    }

    [Fact]
    public async Task GenerateDueTransactionsAsync_CreatesMissedOccurrencesAndAdvancesMarker()
    {
        var recurringId = await SeedAsync(new RecurringTransaction
        {
            Amount = 25m,
            Type = TransactionType.Expense,
            Description = "Café",
            Frequency = RecurrenceFrequency.Daily,
            StartDate = Utc(2026, 10, 1),
            CreatedAt = Utc(2026, 10, 1),
            LastGeneratedDate = Utc(2026, 11, 2),
            IsActive = true
        });

        var created = await _generator.GenerateDueTransactionsAsync();

        Assert.Equal(3, created); // 03, 04 e 05/11

        await using var scope = _services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var dates = await context.Transactions.OrderBy(t => t.Date).Select(t => t.Date).ToListAsync();
        Assert.Equal([Utc(2026, 11, 3), Utc(2026, 11, 4), Utc(2026, 11, 5)], dates);

        var recurring = await context.RecurringTransactions.SingleAsync(r => r.Id == recurringId);
        Assert.Equal(Utc(2026, 11, 5), recurring.LastGeneratedDate);
    }

    [Fact]
    public async Task GenerateDueTransactionsAsync_IsIdempotentWithinTheSameDay()
    {
        await SeedAsync(new RecurringTransaction
        {
            Amount = 100m,
            Type = TransactionType.Income,
            Description = "Freela",
            Frequency = RecurrenceFrequency.Daily,
            StartDate = Utc(2026, 11, 5),
            CreatedAt = Utc(2026, 11, 5),
            IsActive = true
        });

        Assert.Equal(1, await _generator.GenerateDueTransactionsAsync());
        Assert.Equal(0, await _generator.GenerateDueTransactionsAsync());
    }

    [Fact]
    public async Task GenerateDueTransactionsAsync_SkipsInactiveRecurrences()
    {
        await SeedAsync(new RecurringTransaction
        {
            Amount = 50m,
            Type = TransactionType.Expense,
            Description = "Assinatura cancelada",
            Frequency = RecurrenceFrequency.Daily,
            StartDate = Utc(2026, 11, 1),
            CreatedAt = Utc(2026, 11, 1),
            IsActive = false
        });

        Assert.Equal(0, await _generator.GenerateDueTransactionsAsync());
    }

    [Fact]
    public async Task ForeignCurrencyRecurrence_ConvertsEachOccurrenceWithThatDaysRate()
    {
        _rates.SetRate("USD", "BRL", 5.00m, Utc(2026, 11, 4));
        _rates.SetRate("USD", "BRL", 5.50m, Utc(2026, 11, 5));
        await SeedAsync(new RecurringTransaction
        {
            Amount = 50m,
            OriginalAmount = 10m,
            Currency = "USD",
            Type = TransactionType.Expense,
            Description = "Assinatura em dólar",
            Frequency = RecurrenceFrequency.Daily,
            StartDate = Utc(2026, 11, 1),
            CreatedAt = Utc(2026, 11, 1),
            LastGeneratedDate = Utc(2026, 11, 3),
            IsActive = true
        });

        await _generator.GenerateDueTransactionsAsync();

        await using var scope = _services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var generated = await context.Transactions.OrderBy(t => t.Date).ToListAsync();
        Assert.Equal([50.00m, 55.00m], generated.Select(t => t.Amount));
        Assert.All(generated, t =>
        {
            Assert.Equal("USD", t.Currency);
            Assert.Equal(10m, t.OriginalAmount);
        });
        Assert.Equal([5.00m, 5.50m], generated.Select(t => t.ExchangeRate));
    }

    [Fact]
    public async Task RateUnavailable_StopsAndResumesWithoutLosingOccurrences()
    {
        var id = await SeedAsync(new RecurringTransaction
        {
            Amount = 50m,
            OriginalAmount = 10m,
            Currency = "USD",
            Type = TransactionType.Expense,
            Description = "Assinatura",
            Frequency = RecurrenceFrequency.Daily,
            StartDate = Utc(2026, 11, 1),
            CreatedAt = Utc(2026, 11, 1),
            LastGeneratedDate = Utc(2026, 11, 3),
            IsActive = true
        });

        _rates.Unavailable = true;
        Assert.Equal(0, await _generator.GenerateDueTransactionsAsync());

        _rates.Unavailable = false;
        Assert.Equal(2, await _generator.GenerateDueTransactionsAsync());

        await using var scope = _services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(Utc(2026, 11, 5), (await context.RecurringTransactions.SingleAsync(r => r.Id == id)).LastGeneratedDate);
    }

    private async Task<int> SeedAsync(RecurringTransaction recurring)
    {
        await using var scope = _services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var user = new User { Id = Guid.NewGuid().ToString(), Email = "u@example.com", UserName = "u@example.com", CreatedAt = Utc(2026, 1, 1) };
        var category = new Category { UserId = user.Id, Name = "Geral", CreatedAt = Utc(2026, 1, 1) };
        context.Users.Add(user);
        context.Categories.Add(category);
        await context.SaveChangesAsync();

        recurring.UserId = user.Id;
        recurring.CategoryId = category.Id;
        context.RecurringTransactions.Add(recurring);
        await context.SaveChangesAsync();
        return recurring.Id;
    }

    private static DateTime Utc(int year, int month, int day) => new(year, month, day, 0, 0, 0, DateTimeKind.Utc);

    public void Dispose() => _services.Dispose();
}
