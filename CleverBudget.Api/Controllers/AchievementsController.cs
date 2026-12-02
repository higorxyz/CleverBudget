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
public class AchievementsController : ControllerBase
{
    private readonly IAchievementService _achievementService;

    public AchievementsController(IAchievementService achievementService)
    {
        _achievementService = achievementService;
    }

    /// <summary>
    /// Nível, pontos e conquistas do usuário, com o progresso de cada uma.
    /// </summary>
    /// <remarks>
    /// As conquistas são avaliadas a cada chamada; <c>newlyUnlocked</c> lista as que acabaram de ser
    /// desbloqueadas, para o app exibir uma celebração.
    /// </remarks>
    [HttpGet]
    [ProducesResponseType(typeof(AchievementsOverviewDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        Ok(await _achievementService.GetAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!, cancellationToken));
}
