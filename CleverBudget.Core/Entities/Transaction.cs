using CleverBudget.Core.Money;
using CleverBudget.Core.Enums;

namespace CleverBudget.Core.Entities;

public class Transaction
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public TransactionType Type { get; set; }
    public string Description { get; set; } = string.Empty;
    public int CategoryId { get; set; }
    public DateTime Date { get; set; }

    /// <summary>Moeda em que a transação aconteceu (ISO 4217).</summary>
    public string Currency { get; set; } = Currencies.Default;

    /// <summary>Valor na moeda original.</summary>
    public decimal OriginalAmount { get; set; }

    /// <summary>Cotação usada: 1 unidade de <see cref="Currency"/> em moeda principal. 1 quando são iguais.</summary>
    public decimal ExchangeRate { get; set; } = 1m;
    public DateTime CreatedAt { get; set; }
    
    public User User { get; set; } = null!;
    public Category Category { get; set; } = null!;
}