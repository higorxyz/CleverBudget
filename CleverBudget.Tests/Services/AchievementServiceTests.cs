using CleverBudget.Core.Entities;
using CleverBudget.Core.Enums;
using CleverBudget.Core.Gamification;
using CleverBudget.Infrastructure.Data;
using CleverBudget.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace CleverBudget.Tests.Services;

public class AchievementServiceTests : IDisposable
{
    private const string UserId = "gamer";

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero));
    private readonly AppDbContext _context;
    private readonly AchievementService _service;
    private readonly Category _food;
    private readonly Category _salary;

    public AchievementServiceTests()
    {
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _context.Users.Add(new User { Id = UserId, Email = "g@example.com", UserName = "g@example.com", CreatedAt = Utc(2026, 1, 1) });
        _food = new Category { UserId = UserId, Name = "Alimentação", IsDefault = true, CreatedAt = Utc(2026, 1, 1) };
        _salary = new Category { UserId = UserId, Name = "Salário", IsDefault = true, CreatedAt = Utc(2026, 1, 1) };
        _context.Categories.AddRange(_food, _salary);
        _context.SaveChanges();

        _service = new AchievementService(_context, _time);
    }

    [Fact]
    public async Task NewAccount_StartsAtLevelOneWithNothingUnlocked()
    {
        var result = await _service.GetAsync(UserId);

        Assert.Equal(1, result.Level);
        Assert.Equal("Iniciante", result.LevelName);
        Assert.Equal(0, result.Points);
        Assert.Equal(0, result.UnlockedCount);
        Assert.Equal(AchievementCatalog.All.Count, result.TotalCount);
        Assert.Equal("Organizado", result.NextLevelName);
        Assert.Equal(50, result.PointsToNextLevel);
    }

    [Fact]
    public async Task FirstTransaction_UnlocksOnceAndReportsItAsNew()
    {
        AddTransaction(_food, TransactionType.Expense, 10m, Utc(2026, 11, 19));
        await _context.SaveChangesAsync();

        var first = await _service.GetAsync(UserId);
        var second = await _service.GetAsync(UserId);

        Assert.Contains("first_transaction", first.NewlyUnlocked);
        Assert.Empty(second.NewlyUnlocked);
        var achievement = second.Achievements.Single(a => a.Code == "first_transaction");
        Assert.True(achievement.Unlocked);
        Assert.Equal(_time.GetUtcNow().UtcDateTime, achievement.UnlockedAt);
        Assert.Equal(10, second.Points);
        Assert.Equal(1, await _context.UserAchievements.CountAsync());
    }

    [Fact]
    public async Task UnlockedAchievement_IsKeptEvenIfDataIsDeleted()
    {
        AddTransaction(_food, TransactionType.Expense, 10m, Utc(2026, 11, 19));
        await _context.SaveChangesAsync();
        await _service.GetAsync(UserId);

        _context.Transactions.RemoveRange(_context.Transactions);
        await _context.SaveChangesAsync();
        var result = await _service.GetAsync(UserId);

        Assert.True(result.Achievements.Single(a => a.Code == "first_transaction").Unlocked);
    }

    [Fact]
    public async Task Progress_IsReportedForLockedAchievements()
    {
        for (var i = 0; i < 10; i++)
        {
            AddTransaction(_food, TransactionType.Expense, 5m, Utc(2026, 11, 1).AddDays(i * 2));
        }
        await _context.SaveChangesAsync();

        var result = await _service.GetAsync(UserId);

        var fifty = result.Achievements.Single(a => a.Code == "transactions_50");
        Assert.False(fifty.Unlocked);
        Assert.Equal(10, fifty.Current);
        Assert.Equal(20m, fifty.ProgressPercentage);
    }

    [Fact]
    public async Task SevenConsecutiveDays_UnlocksStreak()
    {
        for (var day = 1; day <= 7; day++)
        {
            AddTransaction(_food, TransactionType.Expense, 5m, Utc(2026, 11, day));
        }
        await _context.SaveChangesAsync();

        var result = await _service.GetAsync(UserId);

        Assert.True(result.Achievements.Single(a => a.Code == "streak_7").Unlocked);
        Assert.False(result.Achievements.Single(a => a.Code == "streak_30").Unlocked);
    }

    [Fact]
    public async Task SavingMonths_CountOnlyCompleteMonthsInARow()
    {
        // Agosto e setembro positivos, outubro negativo, novembro (mês atual) positivo mas incompleto.
        foreach (var month in new[] { 8, 9, 11 })
        {
            AddTransaction(_salary, TransactionType.Income, 1000m, Utc(2026, month, 5));
            AddTransaction(_food, TransactionType.Expense, 300m, Utc(2026, month, 6));
        }
        AddTransaction(_salary, TransactionType.Income, 1000m, Utc(2026, 10, 5));
        AddTransaction(_food, TransactionType.Expense, 1500m, Utc(2026, 10, 6));
        await _context.SaveChangesAsync();

        var result = await _service.GetAsync(UserId);

        var saver6 = result.Achievements.Single(a => a.Code == "saver_6");
        Assert.True(result.Achievements.Single(a => a.Code == "saver_1").Unlocked);
        Assert.Equal(2, saver6.Current);
        Assert.False(saver6.Unlocked);
    }

    [Fact]
    public async Task BudgetKeeper_RequiresEveryBudgetOfTheMonthWithinLimit()
    {
        var leisure = new Category { UserId = UserId, Name = "Lazer", CreatedAt = Utc(2026, 1, 1) };
        _context.Categories.Add(leisure);
        await _context.SaveChangesAsync();

        // Setembro: tudo dentro. Outubro: lazer estourou.
        foreach (var month in new[] { 9, 10 })
        {
            _context.Budgets.Add(new Budget { UserId = UserId, CategoryId = _food.Id, Amount = 500m, Month = month, Year = 2026, CreatedAt = Utc(2026, month, 1) });
            _context.Budgets.Add(new Budget { UserId = UserId, CategoryId = leisure.Id, Amount = 200m, Month = month, Year = 2026, CreatedAt = Utc(2026, month, 1) });
            AddTransaction(_food, TransactionType.Expense, 400m, Utc(2026, month, 10));
        }
        AddTransaction(leisure, TransactionType.Expense, 150m, Utc(2026, 9, 12));
        AddTransaction(leisure, TransactionType.Expense, 350m, Utc(2026, 10, 12));
        await _context.SaveChangesAsync();

        var result = await _service.GetAsync(UserId);

        var keeper3 = result.Achievements.Single(a => a.Code == "budget_keeper_3");
        Assert.True(result.Achievements.Single(a => a.Code == "budget_keeper_1").Unlocked);
        Assert.Equal(1, keeper3.Current);
    }

    [Fact]
    public async Task CustomCategoriesAndProfile_AreCounted()
    {
        _context.Categories.Add(new Category { UserId = UserId, Name = "Pets", IsDefault = false, CreatedAt = Utc(2026, 1, 1) });
        var user = await _context.Users.SingleAsync();
        user.EmailConfirmed = true;
        user.PhotoUrl = "https://res.cloudinary.com/x/foto.jpg";
        await _context.SaveChangesAsync();

        var result = await _service.GetAsync(UserId);

        Assert.True(result.Achievements.Single(a => a.Code == "custom_category").Unlocked);
        Assert.True(result.Achievements.Single(a => a.Code == "email_confirmed").Unlocked);
        Assert.True(result.Achievements.Single(a => a.Code == "profile_photo").Unlocked);
        Assert.Equal(30, result.Points);
        Assert.Equal(60m, result.LevelProgressPercentage); // 30 de 50 pontos até o nível 2
    }

    private void AddTransaction(Category category, TransactionType type, decimal amount, DateTime date) =>
        _context.Transactions.Add(new Transaction
        {
            UserId = UserId,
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
