using System.Globalization;
using System.Net;
using System.Text;
using CleverBudget.Core.Options;

namespace CleverBudget.Infrastructure.Email;

/// <summary>
/// Monta o HTML dos e-mails transacionais. Todo valor vindo do usuário passa por <see cref="E"/>.
/// </summary>
public static class EmailTemplates
{
    private const string Primary = "#4A90E2";
    private const string Warning = "#F39C12";
    private const string Danger = "#E74C3C";
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string Welcome(EmailOptions options, string userName, string? confirmationLink, int year)
    {
        var body = new StringBuilder()
            .Append($"<h2 style='color:{Primary};'>🎉 Bem-vindo(a), {E(userName)}!</h2>")
            .Append("<p>Estamos muito felizes em ter você conosco! 🎊</p>")
            .Append("<p>Com o CleverBudget você pode:</p>")
            .Append("<ul style='padding-left:20px;'>")
            .Append("<li>📊 Registrar receitas e despesas</li>")
            .Append("<li>🎯 Definir metas e orçamentos</li>")
            .Append("<li>📈 Gerar relatórios detalhados</li>")
            .Append("<li>💡 Receber insights sobre seus gastos</li>")
            .Append("</ul>");

        if (!string.IsNullOrWhiteSpace(confirmationLink))
        {
            body.Append("<p>Para receber alertas e exportações por e-mail, confirme seu endereço:</p>")
                .Append(LinkButton(confirmationLink, Primary, "Confirmar e-mail"));
        }
        else
        {
            body.Append(Button(options, Primary, "Começar agora"));
        }

        body.Append("<p style='color:#888;font-size:13px;margin-top:32px;'>Se você não se cadastrou no CleverBudget, ignore este e-mail.</p>");

        return Layout(options, Primary, "Seu controle financeiro inteligente", body.ToString(), year);
    }

    public static string EmailConfirmation(EmailOptions options, string userName, string confirmationLink, int year)
    {
        var body = new StringBuilder()
            .Append($"<h2 style='color:{Primary};'>✉️ Confirme seu e-mail</h2>")
            .Append($"<p>Olá <strong>{E(userName)}</strong>,</p>")
            .Append("<p>Clique no botão abaixo para confirmar seu endereço de e-mail. O link vale por 3 dias.</p>")
            .Append(LinkButton(confirmationLink, Primary, "Confirmar e-mail"))
            .Append("<p style='color:#888;font-size:13px;margin-top:32px;'>Se você não pediu esta confirmação, ignore este e-mail.</p>")
            .ToString();

        return Layout(options, Primary, "Confirmação de e-mail", body, year);
    }

    public static string PasswordReset(EmailOptions options, string userName, string resetLink, int year)
    {
        var body = new StringBuilder()
            .Append($"<h2 style='color:{Primary};'>🔑 Redefinição de senha</h2>")
            .Append($"<p>Olá <strong>{E(userName)}</strong>,</p>")
            .Append("<p>Recebemos um pedido para redefinir a senha da sua conta. O link vale por 2 horas e só pode ser usado uma vez.</p>")
            .Append(LinkButton(resetLink, Primary, "Criar nova senha"))
            .Append("<p style='color:#888;font-size:13px;margin-top:32px;'>Se não foi você, ignore este e-mail: sua senha continua a mesma.</p>")
            .ToString();

        return Layout(options, Primary, "Redefinição de senha", body, year);
    }

    public static string GoalAlert(
        EmailOptions options,
        string userName,
        string categoryName,
        decimal currentAmount,
        decimal targetAmount,
        decimal percentage,
        int year)
    {
        var exceeded = percentage >= 100;
        var color = exceeded ? Danger : Warning;
        var emoji = exceeded ? "🚨" : "⚠️";
        var status = exceeded ? "excedida" : "próxima do limite";
        var progress = Math.Clamp(percentage, 0, 100).ToString("F0", CultureInfo.InvariantCulture);

        var body = new StringBuilder()
            .Append($"<h2 style='color:{color};'>{emoji} Alerta de meta!</h2>")
            .Append($"<p>Olá <strong>{E(userName)}</strong>,</p>")
            .Append($"<p>Sua meta para <strong>{E(categoryName)}</strong> está {status}:</p>")
            .Append("<div style='background:#f5f5f5;padding:20px;border-radius:5px;margin:20px 0;'>")
            .Append($"<p style='margin:5px 0;'><strong>Gasto atual:</strong> {Money(currentAmount)}</p>")
            .Append($"<p style='margin:5px 0;'><strong>Meta estabelecida:</strong> {Money(targetAmount)}</p>")
            .Append($"<p style='margin:5px 0;'><strong>Percentual:</strong> {percentage.ToString("F1", PtBr)}%</p>")
            .Append("<div style='background:#ddd;height:20px;border-radius:10px;margin-top:10px;overflow:hidden;'>")
            .Append($"<div style='background:{color};height:100%;width:{progress}%;'></div>")
            .Append("</div></div>")
            .Append(exceeded
                ? $"<p style='color:{Danger};font-weight:bold;'>⚠️ Você ultrapassou sua meta! Considere revisar seus gastos.</p>"
                : $"<p style='color:{Warning};font-weight:bold;'>⚠️ Atenção! Você está próximo do limite da sua meta.</p>")
            .Append(Button(options, color, "Acessar CleverBudget"))
            .ToString();

        return Layout(options, color, "Alerta de meta", body, year);
    }

    public static string BudgetAlert(
        EmailOptions options,
        string categoryName,
        string? categoryIcon,
        decimal budgetAmount,
        decimal spent,
        decimal percentageUsed,
        string alertLevel,
        int year,
        string currency = "BRL")
    {
        var color = percentageUsed >= 100 ? Danger : percentageUsed >= 80 ? Warning : "#DAA520";
        var statusEmoji = percentageUsed >= 100 ? "🔴" : percentageUsed >= 80 ? "🟠" : "🟡";
        var used = Math.Round(percentageUsed, 2).ToString("F2", PtBr);

        var body = new StringBuilder()
            .Append($"<h2 style='color:{color};'>{statusEmoji} Alerta de orçamento — {E(alertLevel)}</h2>")
            .Append("<p>Olá,</p>")
            .Append($"<p>Você atingiu <strong>{used}%</strong> do orçamento da categoria <strong>{E(categoryName)}</strong>.</p>")
            .Append("<h3>📊 Detalhes</h3><ul>")
            .Append($"<li><strong>Categoria:</strong> {E(categoryIcon)} {E(categoryName)}</li>")
            .Append($"<li><strong>Orçamento:</strong> {Money(budgetAmount, currency)}</li>")
            .Append($"<li><strong>Gasto até agora:</strong> {Money(spent, currency)}</li>")
            .Append($"<li><strong>Restante:</strong> {Money(budgetAmount - spent, currency)}</li>")
            .Append($"<li><strong>Utilizado:</strong> {used}%</li>")
            .Append("</ul>")
            .Append(percentageUsed >= 100
                ? $"<p style='color:{Danger};'><strong>⚠️ Você já ultrapassou o limite do orçamento!</strong></p>"
                : percentageUsed >= 80
                    ? $"<p style='color:{Warning};'><strong>⚠️ Cuidado: você está próximo do limite!</strong></p>"
                    : "<p style='color:#DAA520;'>💡 Acompanhe seus gastos para não ultrapassar o orçamento.</p>")
            .Append(Button(options, color, "Ver orçamentos"))
            .ToString();

        return Layout(options, color, "Alerta de orçamento", body, year);
    }

    public static string MonthlyReport(EmailOptions options, string userName, string month, int reportYear, int year)
    {
        var body = new StringBuilder()
            .Append($"<h2 style='color:{Primary};'>📊 Relatório financeiro</h2>")
            .Append($"<p>Olá <strong>{E(userName)}</strong>,</p>")
            .Append($"<p>Seu relatório de <strong>{E(month)}/{reportYear}</strong> está pronto e segue em anexo, com:</p>")
            .Append("<ul style='padding-left:20px;'>")
            .Append("<li>💰 Total de receitas e despesas</li>")
            .Append("<li>📈 Gastos por categoria</li>")
            .Append("<li>🎯 Status das suas metas</li>")
            .Append("</ul>")
            .Append(Button(options, Primary, "Ver detalhes na plataforma"))
            .Append("<p style='color:#888;font-size:13px;margin-top:32px;'>Este é um relatório automático gerado pelo CleverBudget.</p>")
            .ToString();

        return Layout(options, Primary, "Relatório financeiro", body, year);
    }

    public static string ExportReady(EmailOptions options, string artifactName, int year)
    {
        var body = new StringBuilder()
            .Append($"<h2 style='color:{Primary};'>📎 Sua exportação está pronta</h2>")
            .Append($"<p>O arquivo <strong>{E(artifactName)}</strong> foi gerado com sucesso e está anexado a este e-mail.</p>")
            .Append("<p style='color:#888;font-size:13px;margin-top:32px;'>Você recebeu este e-mail porque solicitou uma exportação na sua conta do CleverBudget.</p>")
            .ToString();

        return Layout(options, Primary, "Exportação de dados", body, year);
    }

    private static string Layout(EmailOptions options, string color, string subtitle, string body, int year)
    {
        var support = string.IsNullOrWhiteSpace(options.SupportEmail)
            ? string.Empty
            : $"<p style='margin:0 0 8px 0;'>Dúvidas ou suporte? <a href='mailto:{E(options.SupportEmail)}' style='color:{color};text-decoration:none;'>{E(options.SupportEmail)}</a></p>";

        return $"""
            <html>
            <head>
                <meta charset='UTF-8'>
                <meta name='viewport' content='width=device-width, initial-scale=1.0'>
                <title>CleverBudget</title>
            </head>
            <body style='background:#f4f8fb;font-family:Arial,sans-serif;margin:0;padding:0;'>
                <div style='max-width:600px;margin:40px auto;background:#fff;border-radius:12px;box-shadow:0 2px 8px #0001;overflow:hidden;'>
                    <div style='background:{color};padding:32px 0;text-align:center;'>
                        <h1 style='color:#fff;margin:0;font-size:2.2em;'>CleverBudget</h1>
                        <p style='color:#fff;margin:0;font-size:1.1em;'>{E(subtitle)}</p>
                    </div>
                    <div style='padding:32px;'>{body}</div>
                    <div style='background:#f4f8fb;padding:24px 32px;text-align:center;font-size:13px;color:#888;'>
                        {support}
                        <p style='margin:16px 0 0 0;color:#bbb;'>© {year} CleverBudget</p>
                    </div>
                </div>
            </body>
            </html>
            """;
    }

    private static string Button(EmailOptions options, string color, string label)
    {
        if (string.IsNullOrWhiteSpace(options.AppUrl))
        {
            return string.Empty;
        }

        return $"<div style='text-align:center;margin:40px 0;'><a href='{E(options.AppUrl)}' style='background:{color};color:#fff;padding:14px 32px;border-radius:6px;text-decoration:none;font-size:1.1em;font-weight:bold;'>{E(label)}</a></div>";
    }

    private static string LinkButton(string url, string color, string label) =>
        $"<div style='text-align:center;margin:40px 0;'><a href='{E(url)}' style='background:{color};color:#fff;padding:14px 32px;border-radius:6px;text-decoration:none;font-size:1.1em;font-weight:bold;'>{E(label)}</a></div>" +
        $"<p style='color:#888;font-size:12px;word-break:break-all;'>Se o botão não funcionar, copie este endereço: {E(url)}</p>";

    private static string Money(decimal value, string currency = "BRL")
    {
        var format = (NumberFormatInfo)PtBr.NumberFormat.Clone();
        format.CurrencySymbol = CleverBudget.Core.Money.Currencies.SymbolFor(currency);
        return E(value.ToString("C", format));
    }

    private static string E(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
}
