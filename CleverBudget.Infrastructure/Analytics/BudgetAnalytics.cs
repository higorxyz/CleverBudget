using System.Globalization;
using CleverBudget.Core.DTOs;

namespace CleverBudget.Infrastructure.Analytics;

/// <summary>Métricas calculadas de um orçamento num período.</summary>
public sealed record BudgetMetrics(
    decimal Spent,
    int TransactionsCount,
    DateTime? LastTransactionDate,
    decimal HistoricalAverage,
    decimal ProjectedSpend,
    decimal SuggestedBudget,
    decimal DailyBudget,
    decimal BurnRate,
    decimal BurnRateVariance,
    int DaysElapsed,
    int DaysRemaining,
    decimal BudgetVariance,
    decimal ProjectedVariance);

/// <summary>
/// Regras de análise de orçamento, sem acesso a banco: recebem os números já agregados
/// e devolvem métricas, status e recomendações. Testáveis isoladamente.
/// </summary>
public static class BudgetAnalytics
{
    private static readonly CultureInfo PtCulture = CultureInfo.GetCultureInfo("pt-BR");

    public static BudgetMetrics ComputeMetrics(
        decimal amount,
        int year,
        int month,
        DateTime today,
        decimal spent,
        int transactionsCount,
        DateTime? lastTransactionDate,
        decimal historicalAverage)
    {
        var periodStart = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc);
        var periodEnd = periodStart.AddMonths(1).AddTicks(-1);

        var currentDate = today < periodStart ? periodStart : today;
        if (currentDate > periodEnd)
        {
            currentDate = periodEnd;
        }

        var totalDays = DateTime.DaysInMonth(year, month);
        var rawDaysElapsed = (currentDate - periodStart).TotalDays + 1;
        var daysElapsed = Math.Clamp((int)Math.Floor(rawDaysElapsed <= 0 ? 1 : rawDaysElapsed), 1, totalDays);
        var daysRemaining = Math.Max(0, totalDays - daysElapsed);

        var totalDaysDecimal = (decimal)totalDays;
        var daysElapsedDecimal = (decimal)daysElapsed;

        var dailyBudget = Math.Round(amount / totalDaysDecimal, 2);
        var burnRate = Math.Round(spent / daysElapsedDecimal, 2);
        var burnRateVariance = Math.Round(burnRate - dailyBudget, 2);

        // Projeta a partir do ritmo sem arredondamento: arredondar o burn rate antes de multiplicar
        // fazia a projeção ficar abaixo do já gasto no fim do mês (ex.: 13,33 × 30 = 399,90 < 400).
        var projectedSpend = Math.Max(spent, Math.Round(spent / daysElapsedDecimal * totalDaysDecimal, 2));

        var suggestedBudget = CalculateSuggestedBudget(amount, projectedSpend, historicalAverage);
        var budgetVariance = Math.Round(amount - historicalAverage, 2);
        var projectedVariance = Math.Round(projectedSpend - amount, 2);

        return new BudgetMetrics(
            spent,
            transactionsCount,
            lastTransactionDate,
            historicalAverage,
            projectedSpend,
            suggestedBudget,
            dailyBudget,
            burnRate,
            burnRateVariance,
            daysElapsed,
            daysRemaining,
            budgetVariance,
            projectedVariance);
    }

    public static string DetermineStatus(decimal percentageUsed)
    {
        if (percentageUsed >= 100)
            return "Excedido";
        if (percentageUsed >= 80)
            return "Crítico";
        if (percentageUsed >= 50)
            return "Alerta";

        return "Normal";
    }

    public static decimal CalculateSuggestedBudget(decimal amount, decimal projectedSpend, decimal historicalAverage)
    {
        var suggested = amount;

        if (projectedSpend > amount && projectedSpend > 0)
        {
            suggested = projectedSpend * 1.05m;
        }
        else if (historicalAverage > amount)
        {
            suggested = historicalAverage * 1.1m;
        }
        else if (historicalAverage > 0 && amount > historicalAverage * 1.3m)
        {
            suggested = Math.Max(historicalAverage * 1.15m, amount * 0.9m);
        }

        return Math.Round(Math.Max(0, suggested), 2);
    }

    public static string BuildRecommendation(
        string status,
        decimal budgetAmount,
        decimal projectedVariance,
        decimal budgetVariance,
        decimal historicalAverage,
        decimal suggestedBudget,
        int daysRemaining,
        int transactionsCount,
        decimal burnRateVariance)
    {
        if (status == "Excedido")
        {
            return "Você ultrapassou o orçamento desta categoria. Realocar gastos ou aportar recursos extras evita impacto no saldo do mês.";
        }

        var projectedThreshold = Math.Max(50m, budgetAmount * 0.1m);
        if (projectedVariance > projectedThreshold)
        {
            return "O ritmo atual indica estouro do orçamento. Reduza gastos discricionários ou aumente o limite para absorver despesas essenciais.";
        }

        if (status == "Crítico")
        {
            return daysRemaining > 0
                ? "Você está muito próximo do limite com dias restantes no mês. Controle despesas futuras e priorize itens indispensáveis."
                : "Encerramento do período acima do planejado. Considere ajustar metas ou reforçar a reserva para o próximo mês.";
        }

        if (status == "Alerta")
        {
            if (burnRateVariance > 0)
            {
                return "O gasto diário está acima do ideal. Replaneje compras e monitore as próximas transações.";
            }

            return "Você está entrando na zona de atenção. Acompanhe de perto as despesas para não alcançar níveis críticos.";
        }

        if (historicalAverage > 0 && budgetVariance < -(historicalAverage * 0.1m))
        {
            return "O orçamento está abaixo do seu histórico. Avalie aumentar o limite ou redistribuir recursos de outras categorias.";
        }

        if (historicalAverage > 0 && budgetVariance > historicalAverage * 0.3m && transactionsCount > 0)
        {
            return "Há margem sobrando nesta categoria. Realoque parte do valor para outras metas ou para sua reserva.";
        }

        var reductionThreshold = Math.Max(20m, budgetAmount * 0.05m);
        if (suggestedBudget < budgetAmount && budgetAmount - suggestedBudget >= reductionThreshold)
        {
            return "Você está confortável nesta categoria. Considere reduzir um pouco o orçamento para fortalecer outras prioridades.";
        }

        return "Você está dentro do planejado. Continue acompanhando para manter o desempenho atual.";
    }

    public static BudgetCategorySnapshotDto BuildCategorySnapshot(BudgetResponseDto dto)
    {
        var projectionSlack = dto.ProjectedVariance < 0 ? Math.Abs(dto.ProjectedVariance) : 0m;
        var suggestionSlack = dto.SuggestedBudget < dto.Amount ? dto.Amount - dto.SuggestedBudget : 0m;
        var baseSlack = Math.Max(projectionSlack, suggestionSlack);
        var available = dto.Remaining > 0 ? dto.Remaining : 0m;
        var cappedSlack = Math.Min(dto.Amount * 0.4m, Math.Min(available, baseSlack));
        var potentialReallocation = dto.Status is "Crítico" or "Excedido"
            ? 0m
            : Math.Round(Math.Max(0m, cappedSlack), 2);

        return new BudgetCategorySnapshotDto
        {
            BudgetId = dto.Id,
            CategoryId = dto.CategoryId,
            CategoryName = dto.CategoryName,
            CategoryIcon = dto.CategoryIcon,
            CategoryColor = dto.CategoryColor,
            Amount = dto.Amount,
            Spent = dto.Spent,
            Remaining = dto.Remaining,
            PercentageUsed = dto.PercentageUsed,
            Status = dto.Status,
            ProjectedSpend = dto.ProjectedSpend,
            ProjectedVariance = dto.ProjectedVariance,
            SuggestedBudget = dto.SuggestedBudget,
            BudgetVariance = dto.BudgetVariance,
            PotentialReallocation = potentialReallocation,
            DailyBudget = dto.DailyBudget,
            BurnRate = dto.BurnRate,
            BurnRateVariance = dto.BurnRateVariance,
            TransactionsCount = dto.TransactionsCount,
            LastTransactionDate = dto.LastTransactionDate,
            Recommendation = dto.Recommendation
        };
    }

    public static string BuildOverviewRecommendation(
        IReadOnlyCollection<BudgetCategorySnapshotDto> atRisk,
        IReadOnlyCollection<BudgetCategorySnapshotDto> comfortable,
        decimal suggestedReallocation,
        int month,
        int year)
    {
        var monthName = PtCulture.DateTimeFormat.GetMonthName(month);

        if (atRisk.Count > 0)
        {
            var highlight = atRisk.First();
            var projectedText = highlight.ProjectedVariance > 0
                ? $" com excedente projetado de {highlight.ProjectedVariance.ToString("C", PtCulture)}"
                : string.Empty;

            return $"Há {atRisk.Count} categorias em risco em {monthName}/{year}. Priorize ajustes em {highlight.CategoryName}{projectedText}.";
        }

        if (comfortable.Count > 0 && suggestedReallocation > 0)
        {
            return $"Você pode realocar até {suggestedReallocation.ToString("C", PtCulture)} de categorias confortáveis para reforçar outras prioridades.";
        }

        return $"Os orçamentos de {monthName}/{year} estão sob controle. Continue monitorando para manter o desempenho.";
    }
}
