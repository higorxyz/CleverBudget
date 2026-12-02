using System.Collections.Generic;
using CleverBudget.Core.Enums;

namespace CleverBudget.Core.DTOs;

public class CreateTransactionDto
{
    /// <summary>Valor na moeda informada em <see cref="Currency"/>.</summary>
    public decimal Amount { get; set; }

    /// <summary>Moeda ISO 4217 (ex.: USD). Vazio = moeda principal da conta.</summary>
    public string? Currency { get; set; }

    /// <summary>Cotação manual (1 unidade da moeda em moeda principal). Vazio = cotação do dia via provedor.</summary>
    public decimal? ExchangeRate { get; set; }

    public TransactionType Type { get; set; }
    public string Description { get; set; } = string.Empty;
    public int CategoryId { get; set; }
    public DateTime Date { get; set; }
}

public class UpdateTransactionDto
{
    public decimal? Amount { get; set; }
    public string? Currency { get; set; }
    public decimal? ExchangeRate { get; set; }
    public TransactionType? Type { get; set; }
    public string? Description { get; set; }
    public int? CategoryId { get; set; }
    public DateTime? Date { get; set; }
}

public class TransactionResponseDto
{
    public int Id { get; set; }

    /// <summary>Valor na moeda principal da conta (usado em todos os totais).</summary>
    public decimal Amount { get; set; }

    /// <summary>Moeda em que a transação aconteceu.</summary>
    public string Currency { get; set; } = string.Empty;

    public decimal OriginalAmount { get; set; }
    public decimal ExchangeRate { get; set; }

    public TransactionType Type { get; set; }
    public string Description { get; set; } = string.Empty;
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public string CategoryIcon { get; set; } = string.Empty;
    public string CategoryColor { get; set; } = string.Empty;
    public DateTime Date { get; set; }
    public DateTime CreatedAt { get; set; }
    public TransactionCategoryDto? Category { get; set; }
}

public class TransactionCategoryDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Icon { get; set; }
    public string? Color { get; set; }
    public CategoryKind Kind { get; set; }
    public string Segment { get; set; } = string.Empty;
    public IReadOnlyCollection<string> Tags { get; set; } = Array.Empty<string>();
}

public class TransactionImportOptions
{
    public bool HasHeader { get; set; } = true;
    public string Delimiter { get; set; } = ",";
    public bool UpsertExisting { get; set; }
    public string CategoryFallbackKind { get; set; } = CategoryKind.Essential.ToString();
}

public class TransactionImportResultDto
{
    public int Imported { get; set; }
    public int Skipped { get; set; }
    public List<string> Errors { get; set; } = new();
}