using CleverBudget.Core.Entities;
using CleverBudget.Core.Enums;

namespace CleverBudget.Core.Scheduling;

/// <summary>
/// Regras de calendário das transações recorrentes. Fonte única para o gerador em background
/// e para o cálculo de "próxima geração" exibido na API.
/// </summary>
public static class RecurrenceSchedule
{
    /// <summary>Limite de dias retroativos recuperados de uma vez (ex.: app ficou fora do ar).</summary>
    public const int MaxCatchUpDays = 366;

    private const int MaxLookAheadDays = 366 * 2;

    /// <summary>Indica se a recorrência deve gerar uma transação na data informada.</summary>
    public static bool IsDue(RecurringTransaction recurring, DateTime date)
    {
        var day = date.Date;

        if (day < recurring.StartDate.Date)
        {
            return false;
        }

        if (recurring.EndDate.HasValue && day > recurring.EndDate.Value.Date)
        {
            return false;
        }

        return recurring.Frequency switch
        {
            RecurrenceFrequency.Daily => true,
            RecurrenceFrequency.Weekly => day.DayOfWeek == (recurring.DayOfWeek ?? recurring.StartDate.DayOfWeek),
            RecurrenceFrequency.Monthly => day.Day == ClampDay(day.Year, day.Month, recurring.DayOfMonth ?? recurring.StartDate.Day),
            RecurrenceFrequency.Yearly => day.Month == recurring.StartDate.Month
                && day.Day == ClampDay(day.Year, day.Month, recurring.StartDate.Day),
            _ => false
        };
    }

    /// <summary>
    /// Datas que já deveriam ter sido geradas até <paramref name="today"/> (inclusive) e ainda não foram.
    /// Nunca gera antes da criação da recorrência, para não "inventar" histórico ao cadastrar
    /// uma recorrência com data de início no passado.
    /// </summary>
    public static IReadOnlyList<DateTime> GetPendingOccurrences(RecurringTransaction recurring, DateTime today)
    {
        if (!recurring.IsActive)
        {
            return Array.Empty<DateTime>();
        }

        var end = today.Date;
        if (recurring.EndDate.HasValue && recurring.EndDate.Value.Date < end)
        {
            end = recurring.EndDate.Value.Date;
        }

        var start = recurring.LastGeneratedDate.HasValue
            ? recurring.LastGeneratedDate.Value.Date.AddDays(1)
            : Max(recurring.StartDate.Date, recurring.CreatedAt.Date);

        start = Max(start, recurring.StartDate.Date);
        start = Max(start, today.Date.AddDays(-(MaxCatchUpDays - 1)));

        var result = new List<DateTime>();
        for (var day = start; day <= end; day = day.AddDays(1))
        {
            if (IsDue(recurring, day))
            {
                result.Add(DateTime.SpecifyKind(day, DateTimeKind.Utc));
            }
        }

        return result;
    }

    /// <summary>Todas as datas do intervalo (inclusive) em que a recorrência cai, independentemente do que já foi gerado.</summary>
    public static IReadOnlyList<DateTime> GetOccurrences(RecurringTransaction recurring, DateTime from, DateTime to)
    {
        var result = new List<DateTime>();
        for (var day = from.Date; day <= to.Date; day = day.AddDays(1))
        {
            if (IsDue(recurring, day))
            {
                result.Add(DateTime.SpecifyKind(day, DateTimeKind.Utc));
            }
        }

        return result;
    }

    /// <summary>Próxima data (a partir de hoje) em que uma transação será gerada, ou <c>null</c> se não houver.</summary>
    public static DateTime? GetNextOccurrence(RecurringTransaction recurring, DateTime today)
    {
        if (!recurring.IsActive)
        {
            return null;
        }

        var from = Max(today.Date, recurring.StartDate.Date);
        if (recurring.LastGeneratedDate.HasValue)
        {
            from = Max(from, recurring.LastGeneratedDate.Value.Date.AddDays(1));
        }

        for (var offset = 0; offset <= MaxLookAheadDays; offset++)
        {
            var day = from.AddDays(offset);

            if (recurring.EndDate.HasValue && day > recurring.EndDate.Value.Date)
            {
                return null;
            }

            if (IsDue(recurring, day))
            {
                return DateTime.SpecifyKind(day, DateTimeKind.Utc);
            }
        }

        return null;
    }

    private static int ClampDay(int year, int month, int day) =>
        Math.Clamp(day, 1, DateTime.DaysInMonth(year, month));

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;
}
