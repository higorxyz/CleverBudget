using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CleverBudget.Core.DTOs;
using CleverBudget.Core.Enums;
using CleverBudget.Core.Interfaces;
using CleverBudget.Infrastructure.Data;
using CleverBudget.Infrastructure.Helpers;
using CsvHelper;
using CsvHelper.Configuration;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace CleverBudget.Infrastructure.Services;

public partial class ExportService
{
    public async Task<byte[]> ExportTransactionsToCsvAsync(string userId, DateTime? startDate = null, DateTime? endDate = null, ExportRequestOptions? options = null)
    {
        var resolved = options ?? new ExportRequestOptions();
        var culture = resolved.Culture;
        var start = (startDate ?? _timeProvider.GetUtcNow().UtcDateTime.AddMonths(-12)).Date;
        var end = (endDate ?? _timeProvider.GetUtcNow().UtcDateTime).Date.AddDays(1).AddTicks(-1);

        var transactions = await _context.Transactions
            .Include(t => t.Category)
            .Where(t => t.UserId == userId && t.Date >= start && t.Date <= end)
            .OrderByDescending(t => t.Date)
            .Select(t => new
            {
                t.Date,
                t.Type,
                t.Amount,
                t.Currency,
                t.OriginalAmount,
                t.ExchangeRate,
                CategoryName = t.Category.Name,
                t.Description
            })
            .ToListAsync();

        if (resolved.Variant == ExportVariant.Summary)
        {
            var summary = transactions
                .GroupBy(t => t.Type)
                .Select(g => new
                {
                    Tipo = g.Key.ToString(),
                    Quantidade = g.Count(),
                    ValorTotal = g.Sum(x => x.Amount).ToString("C2", culture)
                })
                .ToList();

            return GenerateCsv(summary, resolved, culture);
        }

        var detailed = transactions.Select(t => new
        {
            Data = t.Date.ToString("d", culture),
            Tipo = t.Type.ToString(),
            Valor = t.Amount.ToString("C2", culture),
            Categoria = t.CategoryName,
            Descricao = t.Description,
            Moeda = t.Currency,
            ValorOriginal = t.OriginalAmount.ToString("N2", culture),
            Cotacao = t.ExchangeRate.ToString("0.########", culture)
        });

        return GenerateCsv(detailed, resolved, culture);
    }

    public async Task<byte[]> ExportCategoriesToCsvAsync(string userId, ExportRequestOptions? options = null)
    {
        var resolved = options ?? new ExportRequestOptions();
        var culture = resolved.Culture;

        var categories = await _context.Categories
            .Where(c => c.UserId == userId)
            .OrderBy(c => c.Name)
            .Select(c => new
            {
                c.Name,
                c.Icon,
                c.Color,
                c.IsDefault,
                c.Kind,
                c.Segment,
                c.Tags,
                c.CreatedAt
            })
            .ToListAsync();

        if (resolved.Variant == ExportVariant.Summary)
        {
            var summary = categories
                .GroupBy(c => c.Kind)
                .Select(g => new
                {
                    Tipo = g.Key.ToString(),
                    Quantidade = g.Count()
                })
                .ToList();

            return GenerateCsv(summary, resolved, culture);
        }

        var detailed = categories.Select(c => new
        {
            Nome = c.Name,
            Icone = c.Icon ?? string.Empty,
            Cor = c.Color ?? string.Empty,
            Padrao = c.IsDefault ? "Sim" : "Não",
            Tipo = c.Kind.ToString(),
            Segmento = c.Segment ?? string.Empty,
            Tags = RenderTags(c.Tags),
            CriadaEm = c.CreatedAt.ToString("d", culture)
        });

        return GenerateCsv(detailed, resolved, culture);
    }

    public async Task<byte[]> ExportGoalsToCsvAsync(string userId, int? month = null, int? year = null, ExportRequestOptions? options = null)
    {
        var resolved = options ?? new ExportRequestOptions();
        var culture = resolved.Culture;

        var query = _context.Goals
            .Include(g => g.Category)
            .Where(g => g.UserId == userId);

        if (month.HasValue)
            query = query.Where(g => g.Month == month.Value);

        if (year.HasValue)
            query = query.Where(g => g.Year == year.Value);

        var goals = await query
            .OrderByDescending(g => g.Year)
            .ThenByDescending(g => g.Month)
            .Select(g => new
            {
                g.Category.Name,
                g.TargetAmount,
                g.Month,
                g.Year,
                g.CreatedAt
            })
            .ToListAsync();

        if (resolved.Variant == ExportVariant.Summary)
        {
            var summary = goals
                .GroupBy(g => new { g.Year, g.Month })
                .Select(g => new
                {
                    Mes = g.Key.Month,
                    Ano = g.Key.Year,
                    Metas = g.Count(),
                    ValorTotal = g.Sum(x => x.TargetAmount).ToString("C2", culture)
                })
                .OrderByDescending(g => g.Ano)
                .ThenByDescending(g => g.Mes)
                .ToList();

            return GenerateCsv(summary, resolved, culture);
        }

        var detailed = goals.Select(g => new
        {
            Mes = g.Month,
            Ano = g.Year,
            Categoria = g.Name,
            MetaValor = g.TargetAmount.ToString("C2", culture),
            CriadaEm = g.CreatedAt.ToString("d", culture)
        });

        return GenerateCsv(detailed, resolved, culture);
    }

    public async Task<byte[]> ExportBudgetOverviewToCsvAsync(string userId, int? year = null, int? month = null, ExportRequestOptions? options = null)
    {
        var resolved = options ?? new ExportRequestOptions();
        var culture = resolved.Culture;
        var overview = await _budgetService.GetOverviewAsync(userId, year, month);

        if (resolved.Variant == ExportVariant.Summary)
        {
            var summary = new[]
            {
                new
                {
                    Referencia = $"{overview.Month}/{overview.Year}",
                    TotalPlanejado = overview.TotalBudget.ToString("C2", culture),
                    TotalGasto = overview.TotalSpent.ToString("C2", culture),
                    Saldo = overview.Remaining.ToString("C2", culture),
                    Utilizacao = $"{overview.PercentageUsed:F2}%",
                    Recomendacao = overview.Recommendation
                }
            };

            return GenerateCsv(summary, resolved, culture);
        }

        var detailed = overview.Categories
            .Select(c => new
            {
                Categoria = c.CategoryName,
                ValorPlanejado = c.Amount.ToString("C2", culture),
                ValorGasto = c.Spent.ToString("C2", culture),
                Saldo = c.Remaining.ToString("C2", culture),
                PercentualUtilizado = $"{c.PercentageUsed:F2}%",
                Status = c.Status,
                GastoProjetado = c.ProjectedSpend.ToString("C2", culture),
                VariacaoProjetada = c.ProjectedVariance.ToString("C2", culture),
                OrcamentoSugerido = c.SuggestedBudget.ToString("C2", culture),
                VariacaoOrcamento = c.BudgetVariance.ToString("C2", culture),
                ReallocacaoPotencial = c.PotentialReallocation.ToString("C2", culture),
                Transacoes = c.TransactionsCount,
                UltimaTransacao = c.LastTransactionDate?.ToString("d", culture) ?? "-",
                Recomendacao = c.Recommendation
            })
            .Prepend(new
            {
                Categoria = "TOTAL",
                ValorPlanejado = overview.TotalBudget.ToString("C2", culture),
                ValorGasto = overview.TotalSpent.ToString("C2", culture),
                Saldo = overview.Remaining.ToString("C2", culture),
                PercentualUtilizado = $"{overview.PercentageUsed:F2}%",
                Status = "Resumo",
                GastoProjetado = overview.TotalSpent.ToString("C2", culture),
                VariacaoProjetada = (overview.TotalSpent - overview.TotalBudget).ToString("C2", culture),
                OrcamentoSugerido = overview.SuggestedReallocation.ToString("C2", culture),
                VariacaoOrcamento = (overview.TotalBudget - overview.TotalSpent).ToString("C2", culture),
                ReallocacaoPotencial = overview.SuggestedReallocation.ToString("C2", culture),
                Transacoes = overview.Categories.Sum(c => c.TransactionsCount),
                UltimaTransacao = "-",
                Recomendacao = overview.Recommendation
            });

        return GenerateCsv(detailed, resolved, culture);
    }

    private static string RenderTags(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        try
        {
            var tags = System.Text.Json.JsonSerializer.Deserialize<string[]>(raw);
            if (tags == null || tags.Length == 0)
            {
                return string.Empty;
            }

            return string.Join(", ", tags.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim()));
        }
        catch
        {
            return raw;
        }
    }

    private byte[] GenerateCsv<T>(IEnumerable<T> records, ExportRequestOptions options, CultureInfo culture)
    {
        using var memoryStream = new MemoryStream();
        using var streamWriter = new StreamWriter(memoryStream, Encoding.UTF8);
        using var csvWriter = new CsvWriter(streamWriter, new CsvConfiguration(culture)
        {
            Delimiter = ";",
            HasHeaderRecord = true,
            TrimOptions = TrimOptions.Trim,
            IgnoreBlankLines = true
        });

        csvWriter.WriteRecords(records);
        streamWriter.Flush();

        return memoryStream.ToArray();
    }



    /// <summary>
    /// Exporta lista de transações para PDF
    /// </summary>
}
