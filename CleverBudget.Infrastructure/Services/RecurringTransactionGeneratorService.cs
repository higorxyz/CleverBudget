using CleverBudget.Core.Entities;
using CleverBudget.Core.Exceptions;
using CleverBudget.Core.Scheduling;
using CleverBudget.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CleverBudget.Infrastructure.Services;

/// <summary>
/// Gera as transações recorrentes. Roda ao iniciar e a cada hora; como recupera as datas
/// perdidas desde a última geração, funciona mesmo em hospedagens que "dormem" (ex.: Render Free).
/// </summary>
public class RecurringTransactionGeneratorService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<RecurringTransactionGeneratorService> _logger;
    private readonly TimeSpan _interval = TimeSpan.FromHours(1);

    public RecurringTransactionGeneratorService(
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<RecurringTransactionGeneratorService> logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("🔄 Serviço de transações recorrentes iniciado");

        // Evita competir com as migrations no startup.
        await Task.Delay(TimeSpan.FromSeconds(10), _timeProvider, stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = _interval;
            try
            {
                await GenerateDueTransactionsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Erro ao gerar transações recorrentes");
                delay = TimeSpan.FromMinutes(5);
            }

            await Task.Delay(delay, _timeProvider, stoppingToken);
        }
    }

    /// <summary>Gera todas as ocorrências pendentes até hoje. Retorna quantas transações foram criadas.</summary>
    public async Task<int> GenerateDueTransactionsAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var converter = scope.ServiceProvider.GetRequiredService<CurrencyConverter>();

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var today = now.Date;

        var candidates = await context.RecurringTransactions
            .Include(r => r.User)
            .Where(r => r.IsActive
                && r.StartDate <= today
                && (r.LastGeneratedDate == null || r.LastGeneratedDate < today))
            .ToListAsync(cancellationToken);

        var generated = 0;

        foreach (var recurring in candidates)
        {
            var pending = RecurrenceSchedule.GetPendingOccurrences(recurring, today);
            if (pending.Count == 0)
            {
                continue;
            }

            foreach (var date in pending)
            {
                ConvertedAmount converted;
                try
                {
                    // Recorrências em moeda estrangeira usam a cotação do dia de cada ocorrência.
                    converted = await converter.ConvertAsync(
                        recurring.User.BaseCurrency,
                        recurring.Currency,
                        recurring.OriginalAmount > 0 ? recurring.OriginalAmount : recurring.Amount,
                        date,
                        cancellationToken: cancellationToken);
                }
                catch (Exception ex) when (ex is ExchangeRateUnavailableException or UnsupportedCurrencyException)
                {
                    // Para nesta data; a próxima rodada retoma daqui, sem perder ocorrências.
                    _logger.LogWarning(ex, "Cotação indisponível; recorrência {RecurringId} retomará na próxima execução.", recurring.Id);
                    break;
                }

                context.Transactions.Add(new Transaction
                {
                    UserId = recurring.UserId,
                    CategoryId = recurring.CategoryId,
                    Amount = converted.BaseAmount,
                    Currency = converted.Currency,
                    OriginalAmount = converted.OriginalAmount,
                    ExchangeRate = converted.ExchangeRate,
                    Type = recurring.Type,
                    Description = recurring.Description,
                    Date = date,
                    CreatedAt = now
                });

                recurring.LastGeneratedDate = date;
                generated++;
            }
        }

        if (generated > 0)
        {
            await context.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("✅ {Count} transação(ões) recorrente(s) gerada(s)", generated);
        }

        return generated;
    }
}
