using System.Net.Http.Json;
using System.Text.Json.Serialization;
using CleverBudget.Core.Interfaces;
using CleverBudget.Core.Options;
using CleverBudget.Infrastructure.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CleverBudget.Infrastructure.Services;

/// <summary>
/// Envio de e-mails transacionais pela API REST do Brevo (https://developers.brevo.com/reference/sendtransacemail).
/// Sem <c>Brevo:ApiKey</c> configurada, nenhum e-mail é enviado e os métodos retornam <c>false</c>.
/// </summary>
public class EmailService : IEmailService
{
    public const string HttpClientName = "Brevo";
    public static readonly Uri BrevoBaseAddress = new("https://api.brevo.com/v3/");

    private readonly HttpClient _httpClient;
    private readonly EmailOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<EmailService> _logger;

    public EmailService(
        HttpClient httpClient,
        IOptions<EmailOptions> options,
        TimeProvider timeProvider,
        ILogger<EmailService> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;

        _httpClient.BaseAddress ??= BrevoBaseAddress;
    }

    private int CurrentYear => _timeProvider.GetUtcNow().Year;

    public Task<bool> SendWelcomeEmailAsync(string toEmail, string userName, string? confirmationLink = null) =>
        SendEmailAsync(
            toEmail,
            "🎉 Bem-vindo ao CleverBudget!",
            EmailTemplates.Welcome(_options, userName, confirmationLink, CurrentYear));

    public Task<bool> SendEmailConfirmationAsync(string toEmail, string userName, string confirmationLink) =>
        SendEmailAsync(
            toEmail,
            "✉️ Confirme seu e-mail no CleverBudget",
            EmailTemplates.EmailConfirmation(_options, userName, confirmationLink, CurrentYear));

    public Task<bool> SendPasswordResetAsync(string toEmail, string userName, string resetLink) =>
        SendEmailAsync(
            toEmail,
            "🔑 Redefinição de senha do CleverBudget",
            EmailTemplates.PasswordReset(_options, userName, resetLink, CurrentYear));

    public Task<bool> SendGoalAlertEmailAsync(string toEmail, string userName, string categoryName, decimal currentAmount, decimal targetAmount, decimal percentage)
    {
        var emoji = percentage >= 100 ? "🚨" : "⚠️";

        return SendEmailAsync(
            toEmail,
            $"{emoji} Alerta de meta: {categoryName}",
            EmailTemplates.GoalAlert(_options, userName, categoryName, currentAmount, targetAmount, percentage, CurrentYear));
    }

    public Task<bool> SendBudgetAlertEmailAsync(string toEmail, string categoryName, string? categoryIcon, decimal budgetAmount, decimal spent, decimal percentageUsed, string alertLevel, string currency = "BRL") =>
        SendEmailAsync(
            toEmail,
            $"🚨 Alerta de orçamento — {alertLevel} do limite atingido",
            EmailTemplates.BudgetAlert(_options, categoryName, categoryIcon, budgetAmount, spent, percentageUsed, alertLevel, CurrentYear, currency));

    public Task<bool> SendMonthlyReportEmailAsync(string toEmail, string userName, byte[] pdfReport, string month, int year) =>
        SendEmailAsync(
            toEmail,
            $"📊 Relatório financeiro — {month}/{year}",
            EmailTemplates.MonthlyReport(_options, userName, month, year, CurrentYear),
            pdfReport,
            $"relatorio-{month}-{year}.pdf");

    public Task<bool> SendExportEmailAsync(string toEmail, string artifactName, byte[] payload) =>
        SendEmailAsync(
            toEmail,
            $"Seu arquivo {artifactName} está pronto",
            EmailTemplates.ExportReady(_options, artifactName, CurrentYear),
            payload,
            artifactName);

    public async Task<bool> SendEmailAsync(string toEmail, string subject, string htmlContent, byte[]? attachment = null, string? attachmentName = null)
    {
        if (!_options.IsConfigured)
        {
            _logger.LogWarning("Brevo não configurado (Brevo__ApiKey); e-mail '{Subject}' não foi enviado.", subject);
            return false;
        }

        if (string.IsNullOrWhiteSpace(toEmail))
        {
            _logger.LogWarning("Destinatário vazio; e-mail '{Subject}' não foi enviado.", subject);
            return false;
        }

        var payload = new BrevoEmailRequest
        {
            Sender = new BrevoContact(_options.FromEmail, _options.FromName),
            To = [new BrevoContact(toEmail, null)],
            Subject = subject,
            HtmlContent = htmlContent,
            Attachment = attachment is { Length: > 0 } && !string.IsNullOrWhiteSpace(attachmentName)
                ? [new BrevoAttachment(Convert.ToBase64String(attachment), attachmentName)]
                : null
        };

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "smtp/email")
            {
                Content = JsonContent.Create(payload)
            };
            request.Headers.Add("api-key", _options.ApiKey);

            using var response = await _httpClient.SendAsync(request);

            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync();
                _logger.LogError(
                    "Brevo recusou o e-mail '{Subject}': {StatusCode} {Error}",
                    subject,
                    (int)response.StatusCode,
                    error);
                return false;
            }

            _logger.LogInformation("E-mail '{Subject}' enviado.", subject);
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogError(ex, "Falha de rede ao enviar o e-mail '{Subject}'.", subject);
            return false;
        }
    }

    private sealed class BrevoEmailRequest
    {
        [JsonPropertyName("sender")]
        public required BrevoContact Sender { get; init; }

        [JsonPropertyName("to")]
        public required BrevoContact[] To { get; init; }

        [JsonPropertyName("subject")]
        public required string Subject { get; init; }

        [JsonPropertyName("htmlContent")]
        public required string HtmlContent { get; init; }

        [JsonPropertyName("attachment")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public BrevoAttachment[]? Attachment { get; init; }
    }

    private sealed record BrevoContact(
        [property: JsonPropertyName("email")] string Email,
        [property: JsonPropertyName("name"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Name);

    private sealed record BrevoAttachment(
        [property: JsonPropertyName("content")] string Content,
        [property: JsonPropertyName("name")] string Name);
}
