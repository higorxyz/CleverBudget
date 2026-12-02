using System.Globalization;
using CleverBudget.Core.DTOs;
using CleverBudget.Core.Entities;
using CleverBudget.Core.Enums;
using CleverBudget.Core.Interfaces;
using CleverBudget.Core.Scheduling;
using CleverBudget.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CleverBudget.Infrastructure.Services;

/// <summary>
/// Previsão por categoria: compromissos exatos (ocorrências das recorrentes) + estimativa dos lançamentos
/// avulsos (média ponderada dos últimos meses, descontando o que veio das recorrentes para não contar em dobro).
/// </summary>
public class ForecastService : IForecastService
{
    public const int MaxHistoryMonths = 6;
    public const int MaxForecastMonths = 12;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;

    public ForecastService(AppDbContext context, TimeProvider timeProvider)
    {
        _context = context;
        _timeProvider = timeProvider;
    }

    public async Task<ForecastDto> GetForecastAsync(string userId, int months = 3, CancellationToken cancellationToken = default)
    {
        months = Math.Clamp(months, 1, MaxForecastMonths);

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var today = DateTime.SpecifyKind(now.Date, DateTimeKind.Utc);
        var currentMonthStart = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var historyStart = currentMonthStart.AddMonths(-MaxHistoryMonths);
        var forecastEnd = currentMonthStart.AddMonths(months);

        var monthlyTotals = await _context.Transactions
            .Where(t => t.UserId == userId && t.Date >= historyStart && t.Date < currentMonthStart.AddMonths(1))
            .GroupBy(t => new { t.CategoryId, t.Type, t.Date.Year, t.Date.Month })
            .Select(g => new MonthlyTotal(g.Key.CategoryId, g.Key.Type, g.Key.Year, g.Key.Month, g.Sum(x => x.Amount)))
            .ToListAsync(cancellationToken);

        var firstActivity = await _context.Transactions
            .Where(t => t.UserId == userId)
            .MinAsync(t => (DateTime?)t.Date, cancellationToken);

        var recurrences = await _context.RecurringTransactions
            .AsNoTracking()
            .Where(r => r.UserId == userId)
            .ToListAsync(cancellationToken);

        var categories = await _context.Categories
            .AsNoTracking()
            .Where(c => c.UserId == userId)
            .ToDictionaryAsync(c => c.Id, cancellationToken);

        var budgets = await _context.Budgets
            .AsNoTracking()
            .Where(b => b.UserId == userId
                && (b.Year * 100 + b.Month) >= (currentMonthStart.Year * 100 + currentMonthStart.Month)
                && (b.Year * 100 + b.Month) < (forecastEnd.Year * 100 + forecastEnd.Month))
            .ToListAsync(cancellationToken);

        var historyMonths = HistoryMonths(currentMonthStart, firstActivity);
        var totals = monthlyTotals.ToDictionary(m => (m.CategoryId, m.Type, m.Year, m.Month), m => m.Total);

        var keys = monthlyTotals.Select(m => (m.CategoryId, m.Type))
            .Concat(recurrences.Where(r => r.IsActive).Select(r => (r.CategoryId, r.Type)))
            .Where(k => k.Type is TransactionType.Income or TransactionType.Expense && categories.ContainsKey(k.CategoryId))
            .Distinct()
            .ToList();

        var variableEstimates = keys.ToDictionary(
            key => key,
            key => EstimateVariable(key, historyMonths, totals, recurrences));

        var result = new ForecastDto
        {
            GeneratedAt = now,
            HistoryMonthsUsed = historyMonths.Count,
            Confidence = historyMonths.Count switch
            {
                >= 4 => "Alta",
                >= 2 => "Média",
                _ => "Baixa"
            }
        };

        decimal cumulative = 0;
        for (var offset = 0; offset < months; offset++)
        {
            var monthStart = currentMonthStart.AddMonths(offset);
            var isCurrent = offset == 0;
            var month = new ForecastMonthDto
            {
                Year = monthStart.Year,
                Month = monthStart.Month,
                MonthName = $"{PtBr.DateTimeFormat.GetMonthName(monthStart.Month)}/{monthStart.Year}",
                IsCurrentMonth = isCurrent
            };

            foreach (var key in keys)
            {
                var line = ProjectCategory(key, monthStart, isCurrent, today, totals, recurrences, variableEstimates[key]);
                if (line.Projected <= 0 && line.Actual <= 0)
                {
                    continue;
                }

                var category = categories[key.CategoryId];
                line.CategoryName = category.Name;
                line.CategoryIcon = category.Icon;
                line.CategoryColor = category.Color;

                if (key.Type == TransactionType.Expense)
                {
                    var budget = budgets.FirstOrDefault(b => b.CategoryId == key.CategoryId && b.Year == monthStart.Year && b.Month == monthStart.Month);
                    if (budget is not null)
                    {
                        line.Budget = budget.Amount;
                        line.ProjectedOverBudget = line.Projected > budget.Amount;
                    }
                }

                month.Categories.Add(line);
            }

            month.Categories = month.Categories
                .OrderByDescending(c => c.Type == nameof(TransactionType.Income))
                .ThenByDescending(c => c.Projected)
                .ToList();

            month.ActualIncomeToDate = Sum(month.Categories, TransactionType.Income, c => c.Actual);
            month.ActualExpensesToDate = Sum(month.Categories, TransactionType.Expense, c => c.Actual);
            month.ProjectedIncome = Sum(month.Categories, TransactionType.Income, c => c.Projected);
            month.ProjectedExpenses = Sum(month.Categories, TransactionType.Expense, c => c.Projected);
            month.ProjectedNet = month.ProjectedIncome - month.ProjectedExpenses;
            cumulative += month.ProjectedNet;
            month.CumulativeNet = cumulative;

            result.Months.Add(month);
        }

        return result;
    }

    /// <summary>Meses completos de histórico, a partir do mês da primeira transação (no máximo 6).</summary>
    private static List<DateTime> HistoryMonths(DateTime currentMonthStart, DateTime? firstActivity)
    {
        var months = new List<DateTime>();
        if (firstActivity is null)
        {
            return months;
        }

        var firstMonth = new DateTime(firstActivity.Value.Year, firstActivity.Value.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        for (var offset = MaxHistoryMonths; offset >= 1; offset--)
        {
            var month = currentMonthStart.AddMonths(-offset);
            if (month >= firstMonth)
            {
                months.Add(month);
            }
        }

        return months;
    }

    /// <summary>Média ponderada (meses recentes pesam mais) dos lançamentos avulsos da categoria.</summary>
    private static decimal EstimateVariable(
        (int CategoryId, TransactionType Type) key,
        IReadOnlyList<DateTime> historyMonths,
        IReadOnlyDictionary<(int, TransactionType, int, int), decimal> totals,
        IReadOnlyCollection<RecurringTransaction> recurrences)
    {
        if (historyMonths.Count == 0)
        {
            return 0m;
        }

        decimal weighted = 0;
        decimal weights = 0;
        for (var i = 0; i < historyMonths.Count; i++)
        {
            var month = historyMonths[i];
            var total = totals.GetValueOrDefault((key.CategoryId, key.Type, month.Year, month.Month));
            var recurring = GeneratedRecurringAmount(key, month, month.AddMonths(1).AddDays(-1), recurrences);
            var weight = i + 1;

            weighted += Math.Max(0, total - recurring) * weight;
            weights += weight;
        }

        return Math.Round(weighted / weights, 2);
    }

    private static ForecastCategoryDto ProjectCategory(
        (int CategoryId, TransactionType Type) key,
        DateTime monthStart,
        bool isCurrent,
        DateTime today,
        IReadOnlyDictionary<(int, TransactionType, int, int), decimal> totals,
        IReadOnlyCollection<RecurringTransaction> recurrences,
        decimal variableEstimate)
    {
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        var line = new ForecastCategoryDto { CategoryId = key.CategoryId, Type = key.Type.ToString() };

        var active = recurrences.Where(r => r.IsActive && r.CategoryId == key.CategoryId && r.Type == key.Type);

        if (!isCurrent)
        {
            line.Committed = active.Sum(r => r.Amount * RecurrenceSchedule.GetOccurrences(r, monthStart, monthEnd).Count);
            line.Variable = variableEstimate;
        }
        else
        {
            line.Actual = totals.GetValueOrDefault((key.CategoryId, key.Type, monthStart.Year, monthStart.Month));

            // Compromissos que ainda vão ser gerados neste mês (a partir de hoje, ainda não lançados).
            line.Committed = active.Sum(r =>
            {
                var from = r.LastGeneratedDate.HasValue && r.LastGeneratedDate.Value.Date >= today
                    ? r.LastGeneratedDate.Value.Date.AddDays(1)
                    : today;
                return r.Amount * RecurrenceSchedule.GetOccurrences(r, from, monthEnd).Count;
            });

            var remainingFraction = (decimal)(monthEnd.Day - today.Day) / monthEnd.Day;
            line.Variable = Math.Round(variableEstimate * remainingFraction, 2);
        }

        line.Committed = Math.Round(line.Committed, 2);
        line.Projected = Math.Round(line.Actual + line.Committed + line.Variable, 2);
        return line;
    }

    /// <summary>
    /// Quanto das recorrentes provavelmente foi lançado no período: ocorrências entre a criação da
    /// recorrência e a última geração registrada.
    /// </summary>
    private static decimal GeneratedRecurringAmount(
        (int CategoryId, TransactionType Type) key,
        DateTime from,
        DateTime to,
        IReadOnlyCollection<RecurringTransaction> recurrences)
    {
        decimal total = 0;
        foreach (var r in recurrences.Where(r => r.CategoryId == key.CategoryId && r.Type == key.Type && r.LastGeneratedDate.HasValue))
        {
            var start = Max(from, Max(r.StartDate.Date, r.CreatedAt.Date));
            var end = Min(to, r.LastGeneratedDate!.Value.Date);
            if (start <= end)
            {
                total += r.Amount * RecurrenceSchedule.GetOccurrences(r, start, end).Count;
            }
        }

        return total;
    }

    private static decimal Sum(IEnumerable<ForecastCategoryDto> lines, TransactionType type, Func<ForecastCategoryDto, decimal> selector) =>
        Math.Round(lines.Where(l => l.Type == type.ToString()).Sum(selector), 2);

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;
    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;

    private sealed record MonthlyTotal(int CategoryId, TransactionType Type, int Year, int Month, decimal Total);
}
