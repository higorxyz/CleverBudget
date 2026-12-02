using CleverBudget.Core.Entities;
using CleverBudget.Core.Enums;
using CleverBudget.Core.Interfaces;
using CleverBudget.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CleverBudget.Infrastructure.Services;

/// <summary>
/// Serviço em background que verifica os orçamentos e envia alertas por email
/// </summary>
public class BudgetAlertService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<BudgetAlertService> _logger;
    private readonly TimeSpan _checkInterval = TimeSpan.FromHours(6);

    public BudgetAlertService(
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<BudgetAlertService> logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("🔔 Serviço de alertas de orçamento iniciado");

        // Pequeno atraso para não competir com as migrations/primeiras requisições ao acordar.
        await Task.Delay(TimeSpan.FromSeconds(30), _timeProvider, stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CheckBudgetAlertsAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Erro ao verificar alertas de orçamento");
            }

            await Task.Delay(_checkInterval, _timeProvider, stoppingToken);
        }
    }

    internal async Task CheckBudgetAlertsAsync()
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var emailService = scope.ServiceProvider.GetRequiredService<IEmailService>();

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var currentMonth = now.Month;
        var currentYear = now.Year;

        var budgets = await context.Budgets
            .Include(b => b.Category)
            .Include(b => b.User)
            // Só envia para endereços confirmados: evita mandar dados para um e-mail que não é do usuário.
            .Where(b => b.Month == currentMonth && b.Year == currentYear && b.User.EmailConfirmed)
            .ToListAsync();

        foreach (var budget in budgets)
        {
            try
            {
                await CheckAndSendAlertsAsync(budget, context, emailService);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Erro ao verificar orçamento ID {BudgetId}", budget.Id);
            }
        }

        await context.SaveChangesAsync();
    }

    private async Task CheckAndSendAlertsAsync(Budget budget, AppDbContext context, IEmailService emailService)
    {
        var spent = await GetSpentForBudgetAsync(budget, context);
        var percentageUsed = budget.Amount > 0 ? (spent / budget.Amount) * 100 : 0;

        if (percentageUsed >= 100 && budget.AlertAt100Percent && !budget.Alert100Sent)
        {
            await SendAlertEmailAsync(budget, spent, percentageUsed, "100%", emailService);
            budget.Alert100Sent = true;
            _logger.LogInformation("📧 Alerta 100% enviado - Orçamento ID {BudgetId}, Categoria: {Category}", 
                budget.Id, budget.Category.Name);
        }
        else if (percentageUsed >= 80 && budget.AlertAt80Percent && !budget.Alert80Sent)
        {
            await SendAlertEmailAsync(budget, spent, percentageUsed, "80%", emailService);
            budget.Alert80Sent = true;
            _logger.LogInformation("📧 Alerta 80% enviado - Orçamento ID {BudgetId}, Categoria: {Category}", 
                budget.Id, budget.Category.Name);
        }
        else if (percentageUsed >= 50 && budget.AlertAt50Percent && !budget.Alert50Sent)
        {
            await SendAlertEmailAsync(budget, spent, percentageUsed, "50%", emailService);
            budget.Alert50Sent = true;
            _logger.LogInformation("📧 Alerta 50% enviado - Orçamento ID {BudgetId}, Categoria: {Category}", 
                budget.Id, budget.Category.Name);
        }
    }

    private static async Task<decimal> GetSpentForBudgetAsync(Budget budget, AppDbContext context)
    {
        var startDate = new DateTime(budget.Year, budget.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var nextMonth = startDate.AddMonths(1);

        return await context.Transactions
            .Where(t =>
                t.UserId == budget.UserId &&
                t.CategoryId == budget.CategoryId &&
                t.Type == TransactionType.Expense &&
                t.Date >= startDate &&
                t.Date < nextMonth)
            .SumAsync(t => t.Amount);
    }

    private static Task SendAlertEmailAsync(
        Budget budget,
        decimal spent,
        decimal percentageUsed,
        string alertLevel,
        IEmailService emailService)
    {
        return emailService.SendBudgetAlertEmailAsync(
            budget.User.Email!,
            budget.Category.Name,
            budget.Category.Icon,
            budget.Amount,
            spent,
            percentageUsed,
            alertLevel,
            budget.User.BaseCurrency);
    }
}
