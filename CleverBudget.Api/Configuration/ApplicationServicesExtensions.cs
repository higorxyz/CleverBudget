using CleverBudget.Application.Validators;
using CleverBudget.Core.Interfaces;
using CleverBudget.Core.Options;
using CleverBudget.Infrastructure.BackgroundJobs;
using CleverBudget.Infrastructure.Notifications;
using CleverBudget.Infrastructure.Services;
using FluentValidation;

namespace CleverBudget.Api.Configuration;

public static class ApplicationServicesExtensions
{
    public static IServiceCollection AddCleverBudgetServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(TimeProvider.System);

        services.Configure<BackupOptions>(configuration.GetSection(BackupOptions.SectionName));
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        services.Configure<CloudinaryOptions>(configuration.GetSection(CloudinaryOptions.SectionName));
        services.Configure<ExchangeRateOptions>(configuration.GetSection(ExchangeRateOptions.SectionName));
        services.AddMemoryCache();

        // Validação automática via FluentValidationFilter (registrado em ApiExtensions).
        services.AddValidatorsFromAssemblyContaining<RegisterDtoValidator>();

        // Domínio
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IUserProfileService, UserProfileService>();
        services.AddScoped<ITransactionService, TransactionService>();
        services.AddScoped<ICategoryService, CategoryService>();
        services.AddScoped<IGoalService, GoalService>();
        services.AddScoped<IBudgetService, BudgetService>();
        services.AddScoped<IRecurringTransactionService, RecurringTransactionService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<IFinancialInsightService, FinancialInsightService>();
        services.AddScoped<IForecastService, ForecastService>();
        services.AddScoped<IAchievementService, AchievementService>();
        services.AddScoped<IAdminService, AdminService>();
        services.AddScoped<IExportService, ExportService>();
        services.AddScoped<IExportDeliveryService, ExportDeliveryService>();
        services.AddScoped<IBackupService, BackupService>();

        // Integrações externas (todas com plano gratuito)
        services.AddHttpClient<IEmailService, EmailService>(client =>
        {
            client.BaseAddress = EmailService.BrevoBaseAddress;
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        services.AddScoped<IImageUploadService, CloudinaryImageUploadService>();
        services.AddHttpClient<IExchangeRateService, ExchangeRateService>((sp, client) =>
        {
            var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<ExchangeRateOptions>>().Value;
            client.BaseAddress = new Uri(options.BaseUrl.EndsWith('/') ? options.BaseUrl : options.BaseUrl + "/");
            client.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddScoped<CurrencyConverter>();
        services.AddSingleton<IRealtimeNotifier>(NullRealtimeNotifier.Instance);

        // Trabalho em background
        services.AddSingleton<BackgroundJobQueue>();
        services.AddSingleton<IBackgroundJobQueue>(sp => sp.GetRequiredService<BackgroundJobQueue>());
        services.AddHostedService<BackgroundJobWorker>();
        services.AddHostedService<RecurringTransactionGeneratorService>();
        services.AddHostedService<BudgetAlertService>();
        services.AddHostedService<BackupSchedulerService>();

        return services;
    }
}
