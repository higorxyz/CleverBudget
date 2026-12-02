using System.Net;
using System.Text.Json;
using CleverBudget.Core.Options;
using CleverBudget.Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CleverBudget.Tests.Services;

public class EmailServiceTests
{
    private static readonly EmailOptions Configured = new()
    {
        ApiKey = "test-api-key",
        FromEmail = "noreply@cleverbudget.com",
        FromName = "CleverBudget",
        AppUrl = "https://app.cleverbudget.test"
    };

    [Fact]
    public async Task SendEmailAsync_WithoutApiKey_ReturnsFalseWithoutCallingBrevo()
    {
        var handler = new RecordingHandler(HttpStatusCode.Created);
        var service = CreateService(new EmailOptions(), handler);

        var result = await service.SendEmailAsync("user@example.com", "Assunto", "<p>Olá</p>");

        Assert.False(result);
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SendEmailAsync_WithoutRecipient_ReturnsFalse(string recipient)
    {
        var handler = new RecordingHandler(HttpStatusCode.Created);
        var service = CreateService(Configured, handler);

        var result = await service.SendEmailAsync(recipient, "Assunto", "<p>Olá</p>");

        Assert.False(result);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task SendEmailAsync_Configured_PostsToBrevoWithApiKeyHeader()
    {
        var handler = new RecordingHandler(HttpStatusCode.Created);
        var service = CreateService(Configured, handler);

        var result = await service.SendEmailAsync("user@example.com", "Assunto", "<p>Olá</p>");

        Assert.True(result);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.brevo.com/v3/smtp/email", request.Uri);
        Assert.Equal("test-api-key", request.ApiKey);

        using var json = JsonDocument.Parse(request.Body);
        Assert.Equal("user@example.com", json.RootElement.GetProperty("to")[0].GetProperty("email").GetString());
        Assert.Equal("noreply@cleverbudget.com", json.RootElement.GetProperty("sender").GetProperty("email").GetString());
        Assert.Equal("Assunto", json.RootElement.GetProperty("subject").GetString());
        Assert.False(json.RootElement.TryGetProperty("attachment", out _));
    }

    [Fact]
    public async Task SendEmailAsync_WithAttachment_SendsBase64Content()
    {
        var handler = new RecordingHandler(HttpStatusCode.Created);
        var service = CreateService(Configured, handler);
        var payload = new byte[] { 1, 2, 3, 4 };

        var result = await service.SendEmailAsync("user@example.com", "Arquivo", "<p>Anexo</p>", payload, "dados.csv");

        Assert.True(result);
        using var json = JsonDocument.Parse(Assert.Single(handler.Requests).Body);
        var attachment = json.RootElement.GetProperty("attachment")[0];
        Assert.Equal("dados.csv", attachment.GetProperty("name").GetString());
        Assert.Equal(Convert.ToBase64String(payload), attachment.GetProperty("content").GetString());
    }

    [Fact]
    public async Task SendEmailAsync_WhenBrevoRejects_ReturnsFalse()
    {
        var handler = new RecordingHandler(HttpStatusCode.Unauthorized, "{\"code\":\"unauthorized\"}");
        var service = CreateService(Configured, handler);

        var result = await service.SendEmailAsync("user@example.com", "Assunto", "<p>Olá</p>");

        Assert.False(result);
    }

    [Fact]
    public async Task SendEmailAsync_OnNetworkFailure_ReturnsFalse()
    {
        var handler = new RecordingHandler(new HttpRequestException("offline"));
        var service = CreateService(Configured, handler);

        var result = await service.SendEmailAsync("user@example.com", "Assunto", "<p>Olá</p>");

        Assert.False(result);
    }

    [Fact]
    public async Task SendWelcomeEmailAsync_EscapesUserProvidedName()
    {
        var handler = new RecordingHandler(HttpStatusCode.Created);
        var service = CreateService(Configured, handler);

        await service.SendWelcomeEmailAsync("user@example.com", "<script>alert(1)</script>");

        var html = HtmlContent(handler);
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.Contains("https://app.cleverbudget.test", html);
    }

    [Fact]
    public async Task SendWelcomeEmailAsync_WithoutAppUrl_OmitsButton()
    {
        var handler = new RecordingHandler(HttpStatusCode.Created);
        var options = new EmailOptions { ApiKey = "k", FromEmail = "noreply@cleverbudget.com" };
        var service = CreateService(options, handler);

        await service.SendWelcomeEmailAsync("user@example.com", "Maria");

        Assert.DoesNotContain("<a href=", HtmlContent(handler));
    }

    [Theory]
    [InlineData(85, "#F39C12")]
    [InlineData(120, "#E74C3C")]
    public async Task SendGoalAlertEmailAsync_UsesColorForSeverity(decimal percentage, string expectedColor)
    {
        var handler = new RecordingHandler(HttpStatusCode.Created);
        var service = CreateService(Configured, handler);

        await service.SendGoalAlertEmailAsync("user@example.com", "Maria", "Alimentação", 850m, 1000m, percentage);

        Assert.Contains(expectedColor, HtmlContent(handler));
    }

    [Fact]
    public async Task SendBudgetAlertEmailAsync_IncludesAmountsAndEscapesCategory()
    {
        var handler = new RecordingHandler(HttpStatusCode.Created);
        var service = CreateService(Configured, handler);

        await service.SendBudgetAlertEmailAsync("user@example.com", "Lazer & <b>Viagem</b>", "🎮", 500m, 450m, 90m, "80%");

        var html = HtmlContent(handler);
        Assert.Contains("Lazer &amp; &lt;b&gt;Viagem&lt;/b&gt;", html);
        Assert.Contains("500,00", html);
        Assert.Contains("450,00", html);
    }

    [Fact]
    public async Task SendMonthlyReportEmailAsync_AttachesPdf()
    {
        var handler = new RecordingHandler(HttpStatusCode.Created);
        var service = CreateService(Configured, handler);

        await service.SendMonthlyReportEmailAsync("user@example.com", "Maria", [0x25, 0x50, 0x44, 0x46], "Novembro", 2026);

        using var json = JsonDocument.Parse(Assert.Single(handler.Requests).Body);
        Assert.Equal("relatorio-Novembro-2026.pdf", json.RootElement.GetProperty("attachment")[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task SendExportEmailAsync_AttachesArtifact()
    {
        var handler = new RecordingHandler(HttpStatusCode.Created);
        var service = CreateService(Configured, handler);

        var result = await service.SendExportEmailAsync("user@example.com", "transacoes.csv", [1, 2, 3]);

        Assert.True(result);
        using var json = JsonDocument.Parse(Assert.Single(handler.Requests).Body);
        Assert.Equal("transacoes.csv", json.RootElement.GetProperty("attachment")[0].GetProperty("name").GetString());
    }

    private static EmailService CreateService(EmailOptions options, RecordingHandler handler) =>
        new(
            new HttpClient(handler) { BaseAddress = EmailService.BrevoBaseAddress },
            Options.Create(options),
            TimeProvider.System,
            NullLogger<EmailService>.Instance);

    private static string HtmlContent(RecordingHandler handler)
    {
        using var json = JsonDocument.Parse(Assert.Single(handler.Requests).Body);
        return json.RootElement.GetProperty("htmlContent").GetString()!;
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _responseBody;
        private readonly Exception? _exception;

        public RecordingHandler(HttpStatusCode status, string responseBody = "{\"messageId\":\"<id@brevo>\"}")
        {
            _status = status;
            _responseBody = responseBody;
        }

        public RecordingHandler(Exception exception)
        {
            _exception = exception;
            _responseBody = string.Empty;
        }

        public List<RecordedRequest> Requests { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (_exception is not null)
            {
                throw _exception;
            }

            Requests.Add(new RecordedRequest(
                request.Method,
                request.RequestUri!.ToString(),
                request.Headers.TryGetValues("api-key", out var keys) ? keys.Single() : null,
                request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken)));

            return new HttpResponseMessage(_status) { Content = new StringContent(_responseBody) };
        }
    }

    private sealed record RecordedRequest(HttpMethod Method, string Uri, string? ApiKey, string Body);
}
