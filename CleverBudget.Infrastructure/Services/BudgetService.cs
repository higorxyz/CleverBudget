using CleverBudget.Core.Common;
using CleverBudget.Core.DTOs;
using CleverBudget.Core.Entities;
using CleverBudget.Core.Enums;
using CleverBudget.Core.Interfaces;
using CleverBudget.Infrastructure.Analytics;
using CleverBudget.Infrastructure.Data;
using CleverBudget.Infrastructure.Extensions;
using CleverBudget.Infrastructure.Notifications;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CleverBudget.Infrastructure.Services;

public class BudgetService : IBudgetService
{
    private readonly AppDbContext _context;
    private readonly IRealtimeNotifier _realtimeNotifier;
    private readonly TimeProvider _timeProvider;
    private static readonly CultureInfo PtCulture = CultureInfo.GetCultureInfo("pt-BR");
    private const int HistoricalMonths = 3;

    public BudgetService(AppDbContext context, IRealtimeNotifier realtimeNotifier, TimeProvider timeProvider)
    {
        _context = context;
        _realtimeNotifier = realtimeNotifier;
        _timeProvider = timeProvider;
    }

    public async Task<IEnumerable<BudgetResponseDto>> GetAllAsync(string userId, int? year = null, int? month = null)
    {
        var query = _context.Budgets
            .Include(b => b.Category)
            .Where(b => b.UserId == userId);

        if (year.HasValue)
            query = query.Where(b => b.Year == year.Value);

        if (month.HasValue)
            query = query.Where(b => b.Month == month.Value);

        var budgets = await query
            .OrderByDescending(b => b.Year)
            .ThenByDescending(b => b.Month)
            .ThenBy(b => b.Category.Name)
            .ToListAsync();

        return await MapToDtosAsync(budgets, userId);
    }

    public async Task<PagedResult<BudgetResponseDto>> GetPagedAsync(
        string userId, 
        PaginationParams paginationParams, 
        int? year = null, 
        int? month = null)
    {
        var query = _context.Budgets
            .Include(b => b.Category)
            .Where(b => b.UserId == userId);

        if (year.HasValue)
            query = query.Where(b => b.Year == year.Value);

        if (month.HasValue)
            query = query.Where(b => b.Month == month.Value);

        query = ApplySorting(query, paginationParams.SortBy, paginationParams.SortOrder);

        var totalCount = await query.CountAsync();
        var items = await query
            .Skip((paginationParams.Page - 1) * paginationParams.PageSize)
            .Take(paginationParams.PageSize)
            .ToListAsync();

        var dtos = await MapToDtosAsync(items, userId);

        return new PagedResult<BudgetResponseDto>(
            dtos,
            paginationParams.Page,
            paginationParams.PageSize,
            totalCount
        );
    }

    public async Task<BudgetResponseDto?> GetByIdAsync(int id, string userId)
    {
        var budget = await _context.Budgets
            .Include(b => b.Category)
            .FirstOrDefaultAsync(b => b.Id == id && b.UserId == userId);

        if (budget == null)
            return null;

        return await MapToDtoAsync(budget, userId);
    }

    public async Task<BudgetResponseDto?> GetByCategoryAndPeriodAsync(int categoryId, int month, int year, string userId)
    {
        var budget = await _context.Budgets
            .Include(b => b.Category)
            .FirstOrDefaultAsync(b => 
                b.CategoryId == categoryId && 
                b.Month == month && 
                b.Year == year && 
                b.UserId == userId);

        if (budget == null)
            return null;

        return await MapToDtoAsync(budget, userId);
    }

    public async Task<BudgetResponseDto?> CreateAsync(CreateBudgetDto dto, string userId)
    {
        var categoryExists = await _context.Categories
            .AnyAsync(c => c.Id == dto.CategoryId && c.UserId == userId);

        if (!categoryExists)
            return null;

        var existingBudget = await _context.Budgets
            .FirstOrDefaultAsync(b => 
                b.CategoryId == dto.CategoryId && 
                b.Month == dto.Month && 
                b.Year == dto.Year && 
                b.UserId == userId);

        if (existingBudget != null)
            return null;

        var budget = new Budget
        {
            UserId = userId,
            CategoryId = dto.CategoryId,
            Amount = dto.Amount,
            Month = dto.Month,
            Year = dto.Year,
            AlertAt50Percent = dto.AlertAt50Percent,
            AlertAt80Percent = dto.AlertAt80Percent,
            AlertAt100Percent = dto.AlertAt100Percent,
            CreatedAt = _timeProvider.GetUtcNow().UtcDateTime
        };

        _context.Budgets.Add(budget);
        await _context.SaveChangesAsync();

        var created = await GetByIdAsync(budget.Id, userId);

        if (created != null)
        {
            await PublishOverviewAsync(userId, budget.Year, budget.Month);
        }

        return created;
    }

    public async Task<BudgetResponseDto?> UpdateAsync(int id, UpdateBudgetDto dto, string userId)
    {
        var budget = await _context.Budgets
            .FirstOrDefaultAsync(b => b.Id == id && b.UserId == userId);

        if (budget == null)
            return null;

        if (dto.Amount.HasValue)
            budget.Amount = dto.Amount.Value;

        if (dto.AlertAt50Percent.HasValue)
            budget.AlertAt50Percent = dto.AlertAt50Percent.Value;

        if (dto.AlertAt80Percent.HasValue)
            budget.AlertAt80Percent = dto.AlertAt80Percent.Value;

        if (dto.AlertAt100Percent.HasValue)
            budget.AlertAt100Percent = dto.AlertAt100Percent.Value;

        await _context.SaveChangesAsync();

        var updated = await GetByIdAsync(budget.Id, userId);

        if (updated != null)
        {
            await PublishOverviewAsync(userId, budget.Year, budget.Month);
        }

        return updated;
    }

    public async Task<bool> DeleteAsync(int id, string userId)
    {
        var budget = await _context.Budgets
            .FirstOrDefaultAsync(b => b.Id == id && b.UserId == userId);

        if (budget == null)
            return false;

        var year = budget.Year;
        var month = budget.Month;

        _context.Budgets.Remove(budget);
        await _context.SaveChangesAsync();

        await PublishOverviewAsync(userId, year, month);

        return true;
    }

    public async Task<IEnumerable<BudgetResponseDto>> GetCurrentMonthBudgetsAsync(string userId)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        return await GetAllAsync(userId, now.Year, now.Month);
    }

    public async Task<decimal> GetTotalBudgetForMonthAsync(string userId, int month, int year)
    {
        return await _context.Budgets
            .Where(b => b.UserId == userId && b.Month == month && b.Year == year)
            .SumAsync(b => b.Amount);
    }

    public async Task<decimal> GetTotalSpentForMonthAsync(string userId, int month, int year)
    {
        var startDate = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc);
        var endDate = startDate.AddMonths(1).AddDays(-1);

        return await _context.Transactions
            .Where(t => 
                t.UserId == userId && 
                t.Type == TransactionType.Expense &&
                t.Date >= startDate && 
                t.Date <= endDate)
            .SumAsync(t => t.Amount);
    }

    public async Task<IReadOnlyCollection<BudgetTrendPointDto>> GetTrendAsync(string userId, int months = 6)
    {
        var boundedMonths = Math.Clamp(months, 1, 24);

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var currentPeriodStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var startPeriod = currentPeriodStart.AddMonths(-(boundedMonths - 1));
        var endPeriod = currentPeriodStart.AddMonths(1).AddTicks(-1);

        var startYear = startPeriod.Year;
        var startMonth = startPeriod.Month;
        var endYear = currentPeriodStart.Year;
        var endMonth = currentPeriodStart.Month;

        var budgetAggregates = await _context.Budgets
            .AsNoTracking()
            .Where(b => b.UserId == userId &&
                        (b.Year > startYear || (b.Year == startYear && b.Month >= startMonth)) &&
                        (b.Year < endYear || (b.Year == endYear && b.Month <= endMonth)))
            .GroupBy(b => new { b.Year, b.Month })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                Total = g.Sum(x => x.Amount),
                Categories = g.Count()
            })
            .ToListAsync();

        var expenseAggregates = await _context.Transactions
            .AsNoTracking()
            .Where(t => t.UserId == userId &&
                        t.Type == TransactionType.Expense &&
                        t.Date >= startPeriod &&
                        t.Date <= endPeriod)
            .GroupBy(t => new { t.Date.Year, t.Date.Month })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                Total = g.Sum(x => x.Amount)
            })
            .ToListAsync();

        var budgetsByPeriod = budgetAggregates.ToDictionary(
            x => (x.Year, x.Month),
            x => (x.Total, x.Categories));

        var expensesByPeriod = expenseAggregates.ToDictionary(
            x => (x.Year, x.Month),
            x => x.Total);

        var trend = new List<BudgetTrendPointDto>(boundedMonths);

        for (var i = 0; i < boundedMonths; i++)
        {
            var period = startPeriod.AddMonths(i);
            var key = (period.Year, period.Month);

            budgetsByPeriod.TryGetValue(key, out var budgetData);
            var planned = budgetData.Total;
            var categoriesTracked = budgetData.Categories;

            expensesByPeriod.TryGetValue(key, out var spent);
            var variance = spent - planned;
            var remaining = planned - spent;
            var coverage = planned > 0 ? Math.Round((spent / planned) * 100, 2) : 0m;

            trend.Add(new BudgetTrendPointDto
            {
                Year = period.Year,
                Month = period.Month,
                MonthName = $"{PtCulture.DateTimeFormat.GetMonthName(period.Month)}/{period.Year}",
                Planned = Math.Round(planned, 2),
                Spent = Math.Round(spent, 2),
                Variance = Math.Round(variance, 2),
                Remaining = Math.Round(remaining, 2),
                CoveragePercent = coverage,
                CategoriesTracked = categoriesTracked
            });
        }

        return trend;
    }

    public async Task<BudgetOverviewDto> GetOverviewAsync(string userId, int? year = null, int? month = null)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var targetYear = year ?? now.Year;
        var targetMonth = month ?? now.Month;

        var budgets = await _context.Budgets
            .Include(b => b.Category)
            .Where(b =>
                b.UserId == userId &&
                b.Year == targetYear &&
                b.Month == targetMonth)
            .ToListAsync();

        if (budgets.Count == 0)
        {
            return new BudgetOverviewDto
            {
                Month = targetMonth,
                Year = targetYear,
                Recommendation = "Cadastre orçamentos para acompanhar seus gastos neste período."
            };
        }

        var responses = await MapToDtosAsync(budgets, userId);

        var snapshots = responses
            .Select(BudgetAnalytics.BuildCategorySnapshot)
            .ToList();

        var totalBudget = snapshots.Sum(x => x.Amount);
        var totalSpent = snapshots.Sum(x => x.Spent);
        var remaining = Math.Max(0m, totalBudget - totalSpent);
        var percentageUsed = totalBudget > 0 ? Math.Round((totalSpent / totalBudget) * 100, 2) : 0m;

        var atRisk = snapshots
            .Where(x =>
                x.Status == "Crítico" ||
                x.Status == "Excedido" ||
                x.ProjectedVariance > 0 ||
                x.BurnRateVariance > 0)
            .OrderByDescending(x => x.ProjectedVariance)
            .ThenByDescending(x => x.PercentageUsed)
            .ToList();

        var comfortable = snapshots
            .Where(x =>
                x.Status == "Normal" &&
                x.ProjectedVariance <= 0)
            .OrderBy(x => x.PercentageUsed)
            .ToList();

        var suggestedReallocation = Math.Round(comfortable.Sum(x => x.PotentialReallocation), 2);

        return new BudgetOverviewDto
        {
            Month = targetMonth,
            Year = targetYear,
            TotalBudget = Math.Round(totalBudget, 2),
            TotalSpent = Math.Round(totalSpent, 2),
            Remaining = Math.Round(remaining, 2),
            PercentageUsed = percentageUsed,
            SuggestedReallocation = suggestedReallocation,
            Categories = snapshots,
            AtRisk = atRisk,
            Comfortable = comfortable,
            Recommendation = BudgetAnalytics.BuildOverviewRecommendation(atRisk, comfortable, suggestedReallocation, targetMonth, targetYear)
        };
    }

    private async Task<BudgetResponseDto> MapToDtoAsync(Budget budget, string userId) =>
        (await MapToDtosAsync([budget], userId))[0];

    /// <summary>
    /// Calcula as métricas de vários orçamentos com uma única consulta agregada
    /// (gasto por categoria × mês), em vez de duas consultas por orçamento.
    /// </summary>
    private async Task<List<BudgetResponseDto>> MapToDtosAsync(IReadOnlyList<Budget> budgets, string userId)
    {
        if (budgets.Count == 0)
        {
            return new List<BudgetResponseDto>();
        }

        var categoryIds = budgets.Select(b => b.CategoryId).Distinct().ToList();
        var periodStarts = budgets.Select(b => new DateTime(b.Year, b.Month, 1, 0, 0, 0, DateTimeKind.Utc)).ToList();
        var rangeStart = periodStarts.Min().AddMonths(-HistoricalMonths);
        var rangeEnd = periodStarts.Max().AddMonths(1);

        var monthlyTotals = await _context.Transactions
            .Where(t =>
                t.UserId == userId &&
                t.Type == TransactionType.Expense &&
                categoryIds.Contains(t.CategoryId) &&
                t.Date >= rangeStart &&
                t.Date < rangeEnd)
            .GroupBy(t => new { t.CategoryId, t.Date.Year, t.Date.Month })
            .Select(g => new MonthlyCategoryTotal(
                g.Key.CategoryId,
                g.Key.Year,
                g.Key.Month,
                g.Sum(x => x.Amount),
                g.Count(),
                g.Max(x => x.Date)))
            .ToListAsync();

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        return budgets
            .Select(budget => BuildDto(budget, ComputeMetrics(budget, monthlyTotals, now)))
            .ToList();
    }

    private static BudgetMetrics ComputeMetrics(Budget budget, IReadOnlyCollection<MonthlyCategoryTotal> monthlyTotals, DateTime now)
    {
        var periodStart = new DateTime(budget.Year, budget.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var historicalStart = periodStart.AddMonths(-HistoricalMonths);

        var current = monthlyTotals.FirstOrDefault(m =>
            m.CategoryId == budget.CategoryId && m.Year == budget.Year && m.Month == budget.Month);

        var historical = monthlyTotals
            .Where(m => m.CategoryId == budget.CategoryId)
            .Where(m =>
            {
                var month = new DateTime(m.Year, m.Month, 1, 0, 0, 0, DateTimeKind.Utc);
                return month >= historicalStart && month < periodStart;
            })
            .Select(m => m.Total)
            .ToList();

        var historicalAverage = historical.Count > 0 ? Math.Round(historical.Average(), 2) : 0m;

        return BudgetAnalytics.ComputeMetrics(
            budget.Amount,
            budget.Year,
            budget.Month,
            now,
            current?.Total ?? 0m,
            current?.Count ?? 0,
            current?.LastDate,
            historicalAverage);
    }

    private sealed record MonthlyCategoryTotal(int CategoryId, int Year, int Month, decimal Total, int Count, DateTime LastDate);

    private static BudgetResponseDto BuildDto(Budget budget, BudgetMetrics metrics)
    {

        var spent = metrics.Spent;
        var remaining = budget.Amount - spent;
        var percentageUsed = budget.Amount > 0 ? (spent / budget.Amount) * 100 : 0;

        var status = BudgetAnalytics.DetermineStatus(percentageUsed);
        var recommendation = BudgetAnalytics.BuildRecommendation(
            status,
            budget.Amount,
            metrics.ProjectedVariance,
            metrics.BudgetVariance,
            metrics.HistoricalAverage,
            metrics.SuggestedBudget,
            metrics.DaysRemaining,
            metrics.TransactionsCount,
            metrics.BurnRateVariance);

        var monthName = PtCulture.DateTimeFormat.GetMonthName(budget.Month);

        return new BudgetResponseDto
        {
            Id = budget.Id,
            CategoryId = budget.CategoryId,
            CategoryName = budget.Category.Name,
            CategoryIcon = budget.Category.Icon ?? "",
            CategoryColor = budget.Category.Color ?? "",
            Amount = budget.Amount,
            Month = budget.Month,
            Year = budget.Year,
            MonthName = $"{monthName}/{budget.Year}",
            Spent = spent,
            Remaining = remaining,
            PercentageUsed = Math.Round(percentageUsed, 2),
            Status = status,
            AlertAt50Percent = budget.AlertAt50Percent,
            AlertAt80Percent = budget.AlertAt80Percent,
            AlertAt100Percent = budget.AlertAt100Percent,
            Alert50Sent = budget.Alert50Sent,
            Alert80Sent = budget.Alert80Sent,
            Alert100Sent = budget.Alert100Sent,
            CreatedAt = budget.CreatedAt,
            HistoricalAverage = metrics.HistoricalAverage,
            ProjectedSpend = metrics.ProjectedSpend,
            SuggestedBudget = metrics.SuggestedBudget,
            BudgetVariance = metrics.BudgetVariance,
            ProjectedVariance = metrics.ProjectedVariance,
            DailyBudget = metrics.DailyBudget,
            BurnRate = metrics.BurnRate,
            BurnRateVariance = metrics.BurnRateVariance,
            DaysElapsed = metrics.DaysElapsed,
            DaysRemaining = metrics.DaysRemaining,
            TransactionsCount = metrics.TransactionsCount,
            LastTransactionDate = metrics.LastTransactionDate,
            Recommendation = recommendation
        };
    }

    private async Task PublishOverviewAsync(string userId, int year, int month)
    {
        var overview = await GetOverviewAsync(userId, year, month);
        await _realtimeNotifier.NotifyBudgetOverviewUpdatedAsync(userId, overview);
    }

    private IQueryable<Budget> ApplySorting(
        IQueryable<Budget> query,
        string? sortBy,
        string? sortOrder)
    {
        var isDescending = sortOrder?.ToLower() == "desc";

        return sortBy?.ToLower() switch
        {
            "amount" => isDescending 
                ? query.OrderByDescending(b => b.Amount) 
                : query.OrderBy(b => b.Amount),
            
            "category" => isDescending 
                ? query.OrderByDescending(b => b.Category.Name) 
                : query.OrderBy(b => b.Category.Name),
            
            "month" => isDescending 
                ? query.OrderByDescending(b => b.Year).ThenByDescending(b => b.Month)
                : query.OrderBy(b => b.Year).ThenBy(b => b.Month),
            
            _ => query.OrderByDescending(b => b.Year)
                      .ThenByDescending(b => b.Month)
                      .ThenBy(b => b.Category.Name)
        };
    }
}
