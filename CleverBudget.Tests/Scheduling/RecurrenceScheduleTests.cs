using CleverBudget.Core.Entities;
using CleverBudget.Core.Enums;
using CleverBudget.Core.Scheduling;

namespace CleverBudget.Tests.Scheduling;

public class RecurrenceScheduleTests
{
    private static DateTime D(int year, int month, int day) => new(year, month, day, 0, 0, 0, DateTimeKind.Utc);

    private static RecurringTransaction Recurring(
        RecurrenceFrequency frequency,
        DateTime start,
        DateTime? created = null,
        DateTime? lastGenerated = null,
        DateTime? end = null,
        int? dayOfMonth = null,
        DayOfWeek? dayOfWeek = null) => new()
    {
        Frequency = frequency,
        StartDate = start,
        CreatedAt = created ?? start,
        LastGeneratedDate = lastGenerated,
        EndDate = end,
        DayOfMonth = dayOfMonth,
        DayOfWeek = dayOfWeek,
        IsActive = true
    };

    [Fact]
    public void Monthly_OnDay31_FallsBackToLastDayOfShortMonths()
    {
        var r = Recurring(RecurrenceFrequency.Monthly, D(2026, 1, 1), dayOfMonth: 31);

        Assert.True(RecurrenceSchedule.IsDue(r, D(2026, 2, 28)));
        Assert.True(RecurrenceSchedule.IsDue(r, D(2026, 4, 30)));
        Assert.True(RecurrenceSchedule.IsDue(r, D(2026, 1, 31)));
        Assert.False(RecurrenceSchedule.IsDue(r, D(2026, 1, 30)));
    }

    [Fact]
    public void Yearly_OnFeb29_RunsOnFeb28InNonLeapYears()
    {
        var r = Recurring(RecurrenceFrequency.Yearly, D(2024, 2, 29));

        Assert.True(RecurrenceSchedule.IsDue(r, D(2025, 2, 28)));
        Assert.True(RecurrenceSchedule.IsDue(r, D(2028, 2, 29)));
        Assert.False(RecurrenceSchedule.IsDue(r, D(2028, 2, 28)));
    }

    [Fact]
    public void Weekly_WithoutExplicitDay_UsesStartDateWeekday()
    {
        var r = Recurring(RecurrenceFrequency.Weekly, D(2026, 11, 2)); // segunda-feira

        Assert.True(RecurrenceSchedule.IsDue(r, D(2026, 11, 9)));
        Assert.False(RecurrenceSchedule.IsDue(r, D(2026, 11, 10)));
    }

    [Fact]
    public void IsDue_RespectsStartAndEndDates()
    {
        var r = Recurring(RecurrenceFrequency.Daily, D(2026, 11, 10), end: D(2026, 11, 20));

        Assert.False(RecurrenceSchedule.IsDue(r, D(2026, 11, 9)));
        Assert.True(RecurrenceSchedule.IsDue(r, D(2026, 11, 20)));
        Assert.False(RecurrenceSchedule.IsDue(r, D(2026, 11, 21)));
    }

    [Fact]
    public void GetPendingOccurrences_RecoversDaysMissedWhileAppWasAsleep()
    {
        // Gerou pela última vez em 01/11; o app ficou "dormindo" e só acordou em 05/11.
        var r = Recurring(RecurrenceFrequency.Daily, D(2026, 10, 1), lastGenerated: D(2026, 11, 1));

        var pending = RecurrenceSchedule.GetPendingOccurrences(r, D(2026, 11, 5));

        Assert.Equal([D(2026, 11, 2), D(2026, 11, 3), D(2026, 11, 4), D(2026, 11, 5)], pending);
    }

    [Fact]
    public void GetPendingOccurrences_MonthlyMissedSalary_IsGeneratedOnWake()
    {
        var r = Recurring(RecurrenceFrequency.Monthly, D(2026, 1, 5), lastGenerated: D(2026, 10, 5), dayOfMonth: 5);

        var pending = RecurrenceSchedule.GetPendingOccurrences(r, D(2026, 11, 7));

        Assert.Equal([D(2026, 11, 5)], pending);
    }

    [Fact]
    public void GetPendingOccurrences_NeverBackfillsBeforeCreation()
    {
        // Cadastrada hoje com início no passado: não deve inventar meses de histórico.
        var r = Recurring(RecurrenceFrequency.Monthly, D(2025, 1, 10), created: D(2026, 11, 15), dayOfMonth: 10);

        Assert.Empty(RecurrenceSchedule.GetPendingOccurrences(r, D(2026, 11, 20)));
        Assert.Equal([D(2026, 12, 10)], RecurrenceSchedule.GetPendingOccurrences(r, D(2026, 12, 10)));
    }

    [Fact]
    public void GetPendingOccurrences_StopsAtEndDate()
    {
        var r = Recurring(RecurrenceFrequency.Daily, D(2026, 11, 1), lastGenerated: D(2026, 11, 1), end: D(2026, 11, 3));

        Assert.Equal([D(2026, 11, 2), D(2026, 11, 3)], RecurrenceSchedule.GetPendingOccurrences(r, D(2026, 11, 30)));
    }

    [Fact]
    public void GetPendingOccurrences_CapsCatchUpWindow()
    {
        var r = Recurring(RecurrenceFrequency.Daily, D(2020, 1, 1), lastGenerated: D(2020, 1, 1));

        var pending = RecurrenceSchedule.GetPendingOccurrences(r, D(2026, 11, 30));

        Assert.Equal(RecurrenceSchedule.MaxCatchUpDays, pending.Count);
        Assert.Equal(D(2026, 11, 30), pending[^1]);
    }

    [Fact]
    public void GetPendingOccurrences_Inactive_ReturnsNothing()
    {
        var r = Recurring(RecurrenceFrequency.Daily, D(2026, 11, 1));
        r.IsActive = false;

        Assert.Empty(RecurrenceSchedule.GetPendingOccurrences(r, D(2026, 11, 5)));
    }

    [Fact]
    public void GetNextOccurrence_HonorsDayOfMonth()
    {
        var r = Recurring(RecurrenceFrequency.Monthly, D(2026, 1, 1), lastGenerated: D(2026, 11, 10), dayOfMonth: 10);

        Assert.Equal(D(2026, 12, 10), RecurrenceSchedule.GetNextOccurrence(r, D(2026, 11, 15)));
    }

    [Fact]
    public void GetNextOccurrence_TodayNotYetGenerated_ReturnsToday()
    {
        var r = Recurring(RecurrenceFrequency.Weekly, D(2026, 11, 2), lastGenerated: D(2026, 11, 2), dayOfWeek: DayOfWeek.Monday);

        Assert.Equal(D(2026, 11, 9), RecurrenceSchedule.GetNextOccurrence(r, D(2026, 11, 9)));
    }

    [Fact]
    public void GetNextOccurrence_AfterEndDate_ReturnsNull()
    {
        var r = Recurring(RecurrenceFrequency.Monthly, D(2026, 1, 1), lastGenerated: D(2026, 11, 1), end: D(2026, 11, 20), dayOfMonth: 1);

        Assert.Null(RecurrenceSchedule.GetNextOccurrence(r, D(2026, 11, 15)));
    }
}
