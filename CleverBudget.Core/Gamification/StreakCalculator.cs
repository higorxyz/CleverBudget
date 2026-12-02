namespace CleverBudget.Core.Gamification;

public static class StreakCalculator
{
    /// <summary>Maior sequência de dias consecutivos presentes na lista.</summary>
    public static int LongestDailyStreak(IEnumerable<DateTime> dates)
    {
        var days = dates.Select(d => d.Date).Distinct().OrderBy(d => d).ToList();
        return LongestRun(days, (previous, current) => current == previous.AddDays(1));
    }

    /// <summary>Maior sequência de meses consecutivos (no calendário) presentes na lista.</summary>
    public static int LongestMonthlyStreak(IEnumerable<(int Year, int Month)> months)
    {
        var ordered = months
            .Select(m => new DateTime(m.Year, m.Month, 1))
            .Distinct()
            .OrderBy(m => m)
            .ToList();

        return LongestRun(ordered, (previous, current) => current == previous.AddMonths(1));
    }

    private static int LongestRun(IReadOnlyList<DateTime> ordered, Func<DateTime, DateTime, bool> isNext)
    {
        if (ordered.Count == 0)
        {
            return 0;
        }

        int longest = 1, current = 1;
        for (var i = 1; i < ordered.Count; i++)
        {
            current = isNext(ordered[i - 1], ordered[i]) ? current + 1 : 1;
            longest = Math.Max(longest, current);
        }

        return longest;
    }
}
