namespace CleverBudget.Core.Interfaces;

public interface IEmailService
{
    /// <summary>
    /// Boas-vindas; com <paramref name="confirmationLink"/>, inclui o botão de confirmação de e-mail.
    /// </summary>
    Task<bool> SendWelcomeEmailAsync(string toEmail, string userName, string? confirmationLink = null);

    Task<bool> SendEmailConfirmationAsync(string toEmail, string userName, string confirmationLink);

    Task<bool> SendPasswordResetAsync(string toEmail, string userName, string resetLink);

    /// <summary>
    /// Envia alerta quando meta atinge 80% ou é excedida
    /// </summary>
    Task<bool> SendGoalAlertEmailAsync(string toEmail, string userName, string categoryName, decimal currentAmount, decimal targetAmount, decimal percentage);

    /// <summary>
    /// Envia alerta de consumo de orçamento (50%, 80% ou 100%)
    /// </summary>
    Task<bool> SendBudgetAlertEmailAsync(string toEmail, string categoryName, string? categoryIcon, decimal budgetAmount, decimal spent, decimal percentageUsed, string alertLevel, string currency = "BRL");

    /// <summary>
    /// Envia relatório financeiro mensal
    /// </summary>
    Task<bool> SendMonthlyReportEmailAsync(string toEmail, string userName, byte[] pdfReport, string month, int year);

    /// <summary>
    /// Envia um arquivo exportado como anexo
    /// </summary>
    Task<bool> SendExportEmailAsync(string toEmail, string artifactName, byte[] payload);

    /// <summary>
    /// Envia email genérico
    /// </summary>
    Task<bool> SendEmailAsync(string toEmail, string subject, string htmlContent, byte[]? attachment = null, string? attachmentName = null);
}
