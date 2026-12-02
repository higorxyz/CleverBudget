using CleverBudget.Core.DTOs;
using CleverBudget.Core.Entities;
using CleverBudget.Core.Enums;
using CleverBudget.Core.Gamification;
using CleverBudget.Core.Interfaces;
using CleverBudget.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CleverBudget.Infrastructure.Services;

/// <summary>
/// Avalia as conquistas a partir dos dados reais do usuário. Conquistas novas são registradas com data;
/// as já desbloqueadas permanecem mesmo que os dados mudem depois.
/// </summary>
public class AchievementService : IAchievementService
{
    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;

    public AchievementService(AppDbContext context, TimeProvider timeProvider)
    {
        _context = context;
        _timeProvider = timeProvider;
    }

    public async Task<AchievementsOverviewDto> GetAsync(string userId, CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var metrics = await MeasureAsync(userId, now, cancellationToken);

        var unlocked = await _context.UserAchievements
            .Where(a => a.UserId == userId)
            .ToDictionaryAsync(a => a.Code, cancellationToken);

        var newlyUnlocked = new List<string>();
        foreach (var definition in AchievementCatalog.All)
        {
            if (!unlocked.ContainsKey(definition.Code) && metrics[definition.Metric] >= definition.Target)
            {
                var record = new UserAchievement { UserId = userId, Code = definition.Code, UnlockedAt = now };
                _context.UserAchievements.Add(record);
                unlocked[definition.Code] = record;
                newlyUnlocked.Add(definition.Code);
            }
        }

        if (newlyUnlocked.Count > 0)
        {
            await _context.SaveChangesAsync(cancellationToken);
        }

        var achievements = AchievementCatalog.All
            .Select(definition =>
            {
                var current = Math.Min(metrics[definition.Metric], definition.Target);
                var record = unlocked.GetValueOrDefault(definition.Code);
                return new AchievementDto
                {
                    Code = definition.Code,
                    Title = definition.Title,
                    Description = definition.Description,
                    Icon = definition.Icon,
                    Points = definition.Points,
                    Current = record is null ? current : definition.Target,
                    Target = definition.Target,
                    ProgressPercentage = record is null ? Math.Round(current * 100m / definition.Target, 0) : 100m,
                    Unlocked = record is not null,
                    UnlockedAt = record?.UnlockedAt
                };
            })
            .OrderByDescending(a => a.Unlocked)
            .ThenByDescending(a => a.ProgressPercentage)
            .ToList();

        var points = achievements.Where(a => a.Unlocked).Sum(a => a.Points);
        var level = AchievementCatalog.LevelFor(points);
        var next = AchievementCatalog.NextLevel(points);

        return new AchievementsOverviewDto
        {
            Level = level.Level,
            LevelName = level.Name,
            Points = points,
            NextLevelName = next?.Name,
            PointsToNextLevel = next is null ? null : next.MinPoints - points,
            LevelProgressPercentage = next is null
                ? 100m
                : Math.Round((points - level.MinPoints) * 100m / (next.MinPoints - level.MinPoints), 0),
            UnlockedCount = achievements.Count(a => a.Unlocked),
            TotalCount = achievements.Count,
            NewlyUnlocked = newlyUnlocked,
            Achievements = achievements
        };
    }

    private async Task<Dictionary<AchievementMetric, int>> MeasureAsync(string userId, DateTime now, CancellationToken cancellationToken)
    {
        var currentMonthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        var user = await _context.Users
            .Where(u => u.Id == userId)
            .Select(u => new { u.EmailConfirmed, u.PhotoUrl })
            .SingleAsync(cancellationToken);

        var transactionDates = await _context.Transactions
            .Where(t => t.UserId == userId)
            .Select(t => t.Date)
            .ToListAsync(cancellationToken);

        // Só meses completos contam para as sequências mensais.
        var monthlyByType = await _context.Transactions
            .Where(t => t.UserId == userId && t.Date < currentMonthStart)
            .GroupBy(t => new { t.Date.Year, t.Date.Month, t.Type })
            .Select(g => new { g.Key.Year, g.Key.Month, g.Key.Type, Total = g.Sum(x => x.Amount) })
            .ToListAsync(cancellationToken);

        var budgets = await _context.Budgets
            .Where(b => b.UserId == userId && (b.Year * 100 + b.Month) < (currentMonthStart.Year * 100 + currentMonthStart.Month))
            .Select(b => new { b.CategoryId, b.Year, b.Month, b.Amount })
            .ToListAsync(cancellationToken);

        var budgetCategoryIds = budgets.Select(b => b.CategoryId).Distinct().ToList();
        var spentByCategoryMonth = await _context.Transactions
            .Where(t => t.UserId == userId && t.Type == TransactionType.Expense && t.Date < currentMonthStart && budgetCategoryIds.Contains(t.CategoryId))
            .GroupBy(t => new { t.CategoryId, t.Date.Year, t.Date.Month })
            .Select(g => new { g.Key.CategoryId, g.Key.Year, g.Key.Month, Total = g.Sum(x => x.Amount) })
            .ToListAsync(cancellationToken);

        var savingMonths = monthlyByType
            .GroupBy(m => (m.Year, m.Month))
            .Where(g =>
                g.Where(x => x.Type == TransactionType.Income).Sum(x => x.Total) >
                g.Where(x => x.Type == TransactionType.Expense).Sum(x => x.Total))
            .Select(g => g.Key);

        var budgetKeeperMonths = budgets
            .GroupBy(b => (b.Year, b.Month))
            .Where(g => g.All(b =>
                (spentByCategoryMonth.FirstOrDefault(s => s.CategoryId == b.CategoryId && s.Year == b.Year && s.Month == b.Month)?.Total ?? 0m) <= b.Amount))
            .Select(g => g.Key);

        return new Dictionary<AchievementMetric, int>
        {
            [AchievementMetric.TransactionCount] = transactionDates.Count,
            [AchievementMetric.CustomCategoryCount] = await _context.Categories.CountAsync(c => c.UserId == userId && !c.IsDefault, cancellationToken),
            [AchievementMetric.BudgetCount] = await _context.Budgets.CountAsync(b => b.UserId == userId, cancellationToken),
            [AchievementMetric.GoalCount] = await _context.Goals.CountAsync(g => g.UserId == userId, cancellationToken),
            [AchievementMetric.RecurringCount] = await _context.RecurringTransactions.CountAsync(r => r.UserId == userId, cancellationToken),
            [AchievementMetric.LongestDailyStreak] = StreakCalculator.LongestDailyStreak(transactionDates),
            [AchievementMetric.LongestBudgetKeeperStreak] = StreakCalculator.LongestMonthlyStreak(budgetKeeperMonths),
            [AchievementMetric.LongestSavingStreak] = StreakCalculator.LongestMonthlyStreak(savingMonths),
            [AchievementMetric.EmailConfirmed] = user.EmailConfirmed ? 1 : 0,
            [AchievementMetric.ProfilePhoto] = string.IsNullOrWhiteSpace(user.PhotoUrl) ? 0 : 1
        };
    }
}
