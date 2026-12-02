using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Asp.Versioning;
using CleverBudget.Core.DTOs;
using CleverBudget.Core.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CleverBudget.Api.Controllers;

[ApiVersion("2.0")]
[ApiController]
[Route("api/v{version:apiVersion}/[controller]")]
[Authorize]
public class ForecastController : ControllerBase
{
    private readonly IForecastService _forecastService;

    public ForecastController(IForecastService forecastService)
    {
        _forecastService = forecastService;
    }

    /// <summary>
    /// Previsão de receitas e despesas por categoria para o mês atual e os seguintes.
    /// </summary>
    /// <remarks>
    /// Cada categoria traz os compromissos conhecidos (ocorrências das transações recorrentes) e a estimativa
    /// dos lançamentos avulsos (média ponderada dos últimos 6 meses). No mês atual, soma também o que já foi lançado.
    /// </remarks>
    /// <param name="months">Quantidade de meses, incluindo o atual (1 a 12, padrão 3).</param>
    [HttpGet]
    [ProducesResponseType(typeof(ForecastDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get([FromQuery, Range(1, 12)] int months = 3, CancellationToken cancellationToken = default)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        return Ok(await _forecastService.GetForecastAsync(userId, months, cancellationToken));
    }
}
