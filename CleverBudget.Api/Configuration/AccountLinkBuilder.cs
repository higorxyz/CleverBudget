using CleverBudget.Core.Interfaces;
using CleverBudget.Core.Options;
using Microsoft.Extensions.Options;

namespace CleverBudget.Api.Configuration;

/// <summary>
/// Links dos e-mails de conta. Com <c>Brevo:AppUrl</c> definido, aponta para as rotas do front-end
/// (<c>/confirm-email</c> e <c>/reset-password</c>); sem ele, para as páginas da própria API em <c>/account</c>.
/// </summary>
public sealed class AccountLinkBuilder : IAccountLinkBuilder
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly EmailOptions _emailOptions;

    public AccountLinkBuilder(IHttpContextAccessor httpContextAccessor, IOptions<EmailOptions> emailOptions)
    {
        _httpContextAccessor = httpContextAccessor;
        _emailOptions = emailOptions.Value;
    }

    public string EmailConfirmation(string userId, string encodedToken) =>
        Build("confirm-email", ("userId", userId), ("token", encodedToken));

    public string PasswordReset(string email, string encodedToken) =>
        Build("reset-password", ("email", email), ("token", encodedToken));

    private string Build(string page, params (string Key, string Value)[] query)
    {
        var baseUrl = string.IsNullOrWhiteSpace(_emailOptions.AppUrl)
            ? $"{ApiBaseUrl()}/account"
            : _emailOptions.AppUrl.TrimEnd('/');

        var queryString = string.Join("&", query.Select(q => $"{q.Key}={Uri.EscapeDataString(q.Value)}"));
        return $"{baseUrl}/{page}?{queryString}";
    }

    private string ApiBaseUrl()
    {
        // Atrás do proxy do Render, UseForwardedHeaders já corrigiu esquema (https) e host.
        var request = _httpContextAccessor.HttpContext?.Request
            ?? throw new InvalidOperationException("Links de conta só podem ser gerados durante uma requisição.");

        return $"{request.Scheme}://{request.Host}{request.PathBase}";
    }
}
