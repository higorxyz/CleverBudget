using Asp.Versioning;
using CleverBudget.Core.DTOs;
using CleverBudget.Core.Interfaces;
using CleverBudget.Core.Money;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CleverBudget.Api.Controllers;

/// <summary>
/// Moedas suportadas e cotações. Cotações: Frankfurter (frankfurter.dev), guardadas em cache no banco.
/// </summary>
[ApiVersion("2.0")]
[ApiController]
[Route("api/v{version:apiVersion}/[controller]")]
[Authorize]
public class CurrenciesController : ControllerBase
{
    private readonly IExchangeRateService _exchangeRates;
    private readonly TimeProvider _timeProvider;

    public CurrenciesController(IExchangeRateService exchangeRates, TimeProvider timeProvider)
    {
        _exchangeRates = exchangeRates;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Lista as moedas aceitas em transações e como moeda principal.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<CurrencyDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken) =>
        Ok(await _exchangeRates.GetSupportedCurrenciesAsync(cancellationToken));

    /// <summary>
    /// Cotação entre duas moedas numa data (padrão: hoje). Útil para pré-visualizar a conversão antes de lançar.
    /// </summary>
    /// <param name="from">Moeda de origem (ex.: USD).</param>
    /// <param name="to">Moeda de destino (ex.: BRL).</param>
    /// <param name="date">Data da cotação (yyyy-MM-dd). Datas futuras usam a cotação mais recente.</param>
    [HttpGet("rate")]
    [ProducesResponseType(typeof(ExchangeRateDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetRate([FromQuery] string from, [FromQuery] string to, [FromQuery] DateTime? date, CancellationToken cancellationToken)
    {
        if (!Currencies.IsWellFormed(from) || !Currencies.IsWellFormed(to))
        {
            return BadRequest(new { message = "Informe códigos de moeda ISO 4217 com 3 letras (ex.: USD, BRL).", errorCode = "INVALID_CURRENCY" });
        }

        var day = (date ?? _timeProvider.GetUtcNow().UtcDateTime).Date;
        var rate = await _exchangeRates.GetRateAsync(from, to, day, cancellationToken);

        return Ok(new ExchangeRateDto
        {
            From = Currencies.Normalize(from),
            To = Currencies.Normalize(to),
            Date = DateTime.SpecifyKind(day, DateTimeKind.Utc),
            Rate = rate
        });
    }
}
