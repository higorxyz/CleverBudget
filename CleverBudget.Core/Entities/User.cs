using CleverBudget.Core.Money;
using Microsoft.AspNetCore.Identity;

namespace CleverBudget.Core.Entities;

public class User : IdentityUser
{
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string? PhotoUrl { get; set; }

    /// <summary>Moeda principal (ISO 4217). Todos os totais, orçamentos e metas usam esta moeda.</summary>
    public string BaseCurrency { get; set; } = Currencies.Default;

    public DateTime CreatedAt { get; set; }
    
    public ICollection<Transaction> Transactions { get; set; } = new List<Transaction>();
    public ICollection<Category> Categories { get; set; } = new List<Category>();
    public ICollection<Goal> Goals { get; set; } = new List<Goal>();
}