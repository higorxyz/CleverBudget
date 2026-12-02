using CleverBudget.Core.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace CleverBudget.Api.Filters;

/// <summary>
/// Converte exceções de regra de negócio em respostas ProblemDetails com o status adequado,
/// em vez de um 500 genérico.
/// </summary>
public sealed class DomainExceptionHandler : IExceptionHandler
{
    private readonly IProblemDetailsService _problemDetails;

    public DomainExceptionHandler(IProblemDetailsService problemDetails)
    {
        _problemDetails = problemDetails;
    }

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, title, code) = exception switch
        {
            UnsupportedCurrencyException => (StatusCodes.Status400BadRequest, "Moeda não suportada", "UNSUPPORTED_CURRENCY"),
            ExchangeRateUnavailableException => (StatusCodes.Status503ServiceUnavailable, "Cotação indisponível", "EXCHANGE_RATE_UNAVAILABLE"),
            BaseCurrencyLockedException => (StatusCodes.Status409Conflict, "Moeda principal bloqueada", "BASE_CURRENCY_LOCKED"),
            _ => (0, string.Empty, string.Empty)
        };

        if (status == 0)
        {
            return false;
        }

        httpContext.Response.StatusCode = status;
        if (status == StatusCodes.Status503ServiceUnavailable)
        {
            httpContext.Response.Headers.RetryAfter = "60";
        }

        return await _problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Title = title,
                Detail = exception.Message,
                Instance = httpContext.Request.Path,
                Extensions = { ["errorCode"] = code }
            }
        });
    }
}
