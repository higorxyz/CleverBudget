using CleverBudget.Core.Gamification;

namespace CleverBudget.Tests.Scheduling;

public class StreakCalculatorTests
{
    [Fact]
    public void LongestDailyStreak_IgnoresDuplicatesAndTimeOfDay()
    {
        var dates = new[]
        {
            new DateTime(2026, 11, 1, 9, 0, 0),
            new DateTime(2026, 11, 1, 18, 0, 0),
            new DateTime(2026, 11, 2),
            new DateTime(2026, 11, 3),
            new DateTime(2026, 11, 5),
            new DateTime(2026, 11, 6)
        };

        Assert.Equal(3, StreakCalculator.LongestDailyStreak(dates));
    }

    [Fact]
    public void LongestMonthlyStreak_CrossesYearBoundary()
    {
        var months = new[] { (2025, 11), (2025, 12), (2026, 1), (2026, 3) };

        Assert.Equal(3, StreakCalculator.LongestMonthlyStreak(months));
    }

    [Fact]
    public void EmptyInput_IsZero()
    {
        Assert.Equal(0, StreakCalculator.LongestDailyStreak([]));
        Assert.Equal(0, StreakCalculator.LongestMonthlyStreak([]));
    }

    [Fact]
    public void Levels_MatchPointThresholds()
    {
        Assert.Equal("Iniciante", AchievementCatalog.LevelFor(0).Name);
        Assert.Equal("Organizado", AchievementCatalog.LevelFor(50).Name);
        Assert.Equal("Mestre das Finanças", AchievementCatalog.LevelFor(10_000).Name);
        Assert.Null(AchievementCatalog.NextLevel(10_000));
        Assert.Equal(AchievementCatalog.All.Count, AchievementCatalog.All.Select(a => a.Code).Distinct().Count());
    }
}
