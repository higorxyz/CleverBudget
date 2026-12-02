namespace CleverBudget.Core.DTOs;

public class CurrencyDto
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Symbol { get; set; } = string.Empty;
}

public class ChangeBaseCurrencyDto
{
    public string Currency { get; set; } = string.Empty;
}

public class ExchangeRateDto
{
    public string From { get; set; } = string.Empty;
    public string To { get; set; } = string.Empty;
    public DateTime Date { get; set; }
    public decimal Rate { get; set; }
}
