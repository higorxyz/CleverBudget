using CleverBudget.Core.Entities;
using CleverBudget.Core.Enums;
using CleverBudget.Infrastructure.Data;
using CleverBudget.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace CleverBudget.Tests.Services;

public class ForecastServiceTests : IDisposable
{
    private const string UserId = "user-forecast";

    // "Hoje" = 15/11/2026: metade de novembro já passou (30 dias; restam 15).
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 15, 10, 0, 0, TimeSpan.Zero));
    private readonly AppDbContext _context;
    private readonly ForecastService _service;
    private readonly Category _food;
    private readonly Category _rent;
    private readonly Category _salary;

    public ForecastServiceTests()
    {
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _context.Users.Add(new User { Id = UserId, Email = "f@example.com", UserName = "f@example.com", CreatedAt = Utc(2026, 1, 1) });
        _food = new Category { UserId = UserId, Name = "Alimentação", CreatedAt = Utc(2026, 1, 1) };
        _rent = new Category { UserId = UserId, Name = "Moradia", CreatedAt = Utc(2026, 1, 1) };
        _salary = new Category { UserId = UserId, Name = "Salário", Kind = CategoryKind.Income, CreatedAt = Utc(2026, 1, 1) };
        _context.Categories.AddRange(_food, _rent, _salary);
        _context.SaveChanges();

        _service = new ForecastService(_context, _time);
    }

    [Fact]
    public async Task NoData_ReturnsEmptyMonthsWithLowConfidence()
    {
        var forecast = await _service.GetForecastAsync(UserId, months: 3);

        Assert.Equal(3, forecast.Months.Count);
        Assert.Equal("Baixa", forecast.Confidence);
        Assert.Equal(0, forecast.HistoryMonthsUsed);
        Assert.All(forecast.Months, m => Assert.Empty(m.Categories));
        Assert.True(forecast.Months[0].IsCurrentMonth);
        Assert.Equal(12, forecast.Months[1].Month);
        Assert.Equal(2027, forecast.Months[2].Year);
    }

    [Fact]
    public async Task VariableSpending_UsesWeightedAverageOfHistory()
    {
        // Mai–out com gasto avulso crescente: 100, 100, 100, 100, 100, 400.
        // Pesos 1..6 → (100*(1+2+3+4+5) + 400*6) / 21 = 3900/21 = 185,71.
        for (var month = 5; month <= 9; month++)
        {
            AddTransaction(_food, TransactionType.Expense, 100m, Utc(2026, month, 10));
        }
        AddTransaction(_food, TransactionType.Expense, 400m, Utc(2026, 10, 10));
        await _context.SaveChangesAsync();

        var forecast = await _service.GetForecastAsync(UserId, months: 2);

        Assert.Equal(6, forecast.HistoryMonthsUsed);
        Assert.Equal("Alta", forecast.Confidence);
        var december = forecast.Months[1].Categories.Single(c => c.CategoryId == _food.Id);
        Assert.Equal(185.71m, december.Variable);
        Assert.Equal(0m, december.Committed);
        Assert.Equal(185.71m, december.Projected);
    }

    [Fact]
    public async Task Recurrences_AreCommittedExactly_AndNotDoubleCountedAsVariable()
    {
        // Aluguel recorrente de 1.500 todo dia 5, gerado desde junho; o histórico contém esses lançamentos.
        var rent = new RecurringTransaction
        {
            UserId = UserId,
            CategoryId = _rent.Id,
            Amount = 1500m,
            Type = TransactionType.Expense,
            Description = "Aluguel",
            Frequency = RecurrenceFrequency.Monthly,
            DayOfMonth = 5,
            StartDate = Utc(2026, 6, 1),
            CreatedAt = Utc(2026, 6, 1),
            LastGeneratedDate = Utc(2026, 11, 5),
            IsActive = true
        };
        _context.RecurringTransactions.Add(rent);
        for (var month = 6; month <= 11; month++)
        {
            AddTransaction(_rent, TransactionType.Expense, 1500m, Utc(2026, month, 5));
        }
        await _context.SaveChangesAsync();

        var forecast = await _service.GetForecastAsync(UserId, months: 3);

        var november = forecast.Months[0].Categories.Single(c => c.CategoryId == _rent.Id);
        Assert.Equal(1500m, november.Actual);
        Assert.Equal(0m, november.Committed);   // já gerado no dia 5
        Assert.Equal(0m, november.Variable);    // nada avulso: o histórico era todo recorrente
        Assert.Equal(1500m, november.Projected);

        var december = forecast.Months[1].Categories.Single(c => c.CategoryId == _rent.Id);
        Assert.Equal(1500m, december.Committed);
        Assert.Equal(0m, december.Variable);
        Assert.Equal(1500m, december.Projected);
    }

    [Fact]
    public async Task CurrentMonth_CombinesActualRemainingCommitmentsAndProratedVariable()
    {
        // Avulso médio de 300/mês em setembro e outubro (confiança média).
        AddTransaction(_food, TransactionType.Expense, 300m, Utc(2026, 9, 3));
        AddTransaction(_food, TransactionType.Expense, 300m, Utc(2026, 10, 3));
        // Já gastou 120 em novembro.
        AddTransaction(_food, TransactionType.Expense, 120m, Utc(2026, 11, 2));
        // Salário recorrente no dia 25: ainda vai cair neste mês.
        _context.RecurringTransactions.Add(new RecurringTransaction
        {
            UserId = UserId,
            CategoryId = _salary.Id,
            Amount = 5000m,
            Type = TransactionType.Income,
            Description = "Salário",
            Frequency = RecurrenceFrequency.Monthly,
            DayOfMonth = 25,
            StartDate = Utc(2026, 11, 1),
            CreatedAt = Utc(2026, 11, 1),
            IsActive = true
        });
        await _context.SaveChangesAsync();

        var forecast = await _service.GetForecastAsync(UserId, months: 1);
        var november = forecast.Months.Single();

        Assert.Equal("Média", forecast.Confidence);
        var food = november.Categories.Single(c => c.CategoryId == _food.Id);
        Assert.Equal(120m, food.Actual);
        Assert.Equal(150m, food.Variable);           // 300 × (15 dias restantes / 30)
        Assert.Equal(270m, food.Projected);

        var salary = november.Categories.Single(c => c.CategoryId == _salary.Id);
        Assert.Equal(5000m, salary.Committed);

        Assert.Equal(5000m, november.ProjectedIncome);
        Assert.Equal(270m, november.ProjectedExpenses);
        Assert.Equal(4730m, november.ProjectedNet);
        Assert.Equal("Income", november.Categories[0].Type); // receitas primeiro
    }

    [Fact]
    public async Task CumulativeNet_AccumulatesAcrossMonths()
    {
        _context.RecurringTransactions.Add(new RecurringTransaction
        {
            UserId = UserId,
            CategoryId = _salary.Id,
            Amount = 1000m,
            Type = TransactionType.Income,
            Description = "Freela",
            Frequency = RecurrenceFrequency.Monthly,
            DayOfMonth = 20,
            StartDate = Utc(2026, 11, 1),
            CreatedAt = Utc(2026, 11, 1),
            IsActive = true
        });
        await _context.SaveChangesAsync();

        var forecast = await _service.GetForecastAsync(UserId, months: 3);

        Assert.Equal([1000m, 2000m, 3000m], forecast.Months.Select(m => m.CumulativeNet));
    }

    [Fact]
    public async Task Budget_IsComparedWithProjection()
    {
        AddTransaction(_food, TransactionType.Expense, 800m, Utc(2026, 10, 3));
        _context.Budgets.Add(new Budget { UserId = UserId, CategoryId = _food.Id, Amount = 500m, Month = 12, Year = 2026, CreatedAt = Utc(2026, 11, 1) });
        await _context.SaveChangesAsync();

        var forecast = await _service.GetForecastAsync(UserId, months: 2);

        var december = forecast.Months[1].Categories.Single(c => c.CategoryId == _food.Id);
        Assert.Equal(500m, december.Budget);
        Assert.True(december.ProjectedOverBudget);
    }

    [Fact]
    public async Task OtherUsersData_IsIgnored()
    {
        _context.Users.Add(new User { Id = "other", Email = "o@example.com", UserName = "o@example.com", CreatedAt = Utc(2026, 1, 1) });
        var otherCategory = new Category { UserId = "other", Name = "Outro", CreatedAt = Utc(2026, 1, 1) };
        _context.Categories.Add(otherCategory);
        await _context.SaveChangesAsync();
        AddTransaction(otherCategory, TransactionType.Expense, 999m, Utc(2026, 10, 3), userId: "other");
        await _context.SaveChangesAsync();

        var forecast = await _service.GetForecastAsync(UserId, months: 2);

        Assert.All(forecast.Months, m => Assert.Empty(m.Categories));
    }

    private void AddTransaction(Category category, TransactionType type, decimal amount, DateTime date, string userId = UserId) =>
        _context.Transactions.Add(new Transaction
        {
            UserId = userId,
            CategoryId = category.Id,
            Type = type,
            Amount = amount,
            Description = "t",
            Date = date,
            CreatedAt = date
        });

    private static DateTime Utc(int year, int month, int day) => new(year, month, day, 0, 0, 0, DateTimeKind.Utc);

    public void Dispose() => _context.Dispose();
}
