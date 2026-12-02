namespace CleverBudget.Core.DTOs;

/// <summary>Projeção de receitas e despesas para os próximos meses.</summary>
public class ForecastDto
{
    public DateTime GeneratedAt { get; set; }

    /// <summary>Quantos meses completos de histórico embasam a estimativa dos gastos variáveis (até 6).</summary>
    public int HistoryMonthsUsed { get; set; }

    /// <summary>Baixa (0–1 mês de histórico), Média (2–3) ou Alta (4+).</summary>
    public string Confidence { get; set; } = "Baixa";

    public List<ForecastMonthDto> Months { get; set; } = new();
}

public class ForecastMonthDto
{
    public int Year { get; set; }
    public int Month { get; set; }
    public string MonthName { get; set; } = string.Empty;

    /// <summary>O mês corrente mistura valores reais (até hoje) com a projeção do restante.</summary>
    public bool IsCurrentMonth { get; set; }

    public decimal ActualIncomeToDate { get; set; }
    public decimal ActualExpensesToDate { get; set; }

    public decimal ProjectedIncome { get; set; }
    public decimal ProjectedExpenses { get; set; }
    public decimal ProjectedNet { get; set; }

    /// <summary>Saldo projetado acumulado desde o primeiro mês da previsão.</summary>
    public decimal CumulativeNet { get; set; }

    public List<ForecastCategoryDto> Categories { get; set; } = new();
}

public class ForecastCategoryDto
{
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public string? CategoryIcon { get; set; }
    public string? CategoryColor { get; set; }

    /// <summary>Income ou Expense.</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>Valor já lançado no mês (só no mês corrente).</summary>
    public decimal Actual { get; set; }

    /// <summary>Compromissos conhecidos: ocorrências futuras das transações recorrentes.</summary>
    public decimal Committed { get; set; }

    /// <summary>Estimativa dos lançamentos avulsos, a partir do histórico.</summary>
    public decimal Variable { get; set; }

    public decimal Projected { get; set; }

    /// <summary>Orçamento cadastrado para a categoria no mês, se houver.</summary>
    public decimal? Budget { get; set; }

    public bool ProjectedOverBudget { get; set; }
}
