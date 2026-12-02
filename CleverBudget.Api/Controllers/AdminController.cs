using System.Reflection;
using Asp.Versioning;
using CleverBudget.Core.Common;
using CleverBudget.Core.DTOs;
using CleverBudget.Core.Interfaces;
using CleverBudget.Core.Options;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CleverBudget.Api.Controllers;

/// <summary>
/// Painel do administrador (contas em Admin__Emails). Mostra números agregados e permite gerenciar contas,
/// sem expor valores financeiros de nenhum usuário.
/// </summary>
[ApiVersion("2.0")]
[ApiController]
[Route("api/v{version:apiVersion}/[controller]")]
[Authorize(Policy = AdminOptions.PolicyName)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public class AdminController : ControllerBase
{
    private static readonly DateTime StartedAt = DateTime.UtcNow;

    private readonly IAdminService _adminService;
    private readonly IAuthService _authService;
    private readonly IHostEnvironment _environment;

    public AdminController(IAdminService adminService, IAuthService authService, IHostEnvironment environment)
    {
        _adminService = adminService;
        _authService = authService;
        _environment = environment;
    }

    /// <summary>
    /// Visão geral: usuários, volume de dados, uso do banco em relação ao limite do plano e informações do servidor.
    /// </summary>
    [HttpGet("overview")]
    [ProducesResponseType(typeof(AdminOverviewDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Overview(CancellationToken cancellationToken)
    {
        var overview = await _adminService.GetOverviewAsync(cancellationToken);
        var now = DateTime.UtcNow;

        overview.Runtime = new AdminRuntimeDto
        {
            Version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "desconhecida",
            Environment = _environment.EnvironmentName,
            StartedAt = StartedAt,
            UptimeMinutes = Math.Round((now - StartedAt).TotalMinutes, 1),
            ServerTimeUtc = now
        };

        return Ok(overview);
    }

    /// <summary>
    /// Lista as contas (mais recentes primeiro), com status e atividade.
    /// </summary>
    /// <param name="page">Página (padrão 1).</param>
    /// <param name="pageSize">Itens por página (1–100, padrão 20).</param>
    /// <param name="search">Filtra por e-mail ou nome.</param>
    [HttpGet("users")]
    [ProducesResponseType(typeof(PagedResult<AdminUserDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Users([FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string? search = null, CancellationToken cancellationToken = default) =>
        Ok(await _adminService.GetUsersAsync(page, pageSize, search, cancellationToken));

    /// <summary>
    /// Desbloqueia uma conta bloqueada por tentativas de login.
    /// </summary>
    [HttpPost("users/{id}/unlock")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Unlock(string id) => ToResponse(await _adminService.UnlockUserAsync(id));

    /// <summary>
    /// Encerra todas as sessões da conta (ex.: suspeita de acesso indevido).
    /// </summary>
    [HttpPost("users/{id}/revoke-sessions")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RevokeSessions(string id) => ToResponse(await _adminService.RevokeSessionsAsync(id));

    /// <summary>
    /// Reenvia o e-mail de confirmação para a conta.
    /// </summary>
    [HttpPost("users/{id}/resend-confirmation")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResendConfirmation(string id) => ToResponse(await _authService.ResendEmailConfirmationAsync(id));

    private IActionResult ToResponse(OperationResult result)
    {
        if (result.Success)
        {
            return NoContent();
        }

        var body = new { message = result.ErrorMessage, errorCode = result.ErrorCode };
        return result.ErrorCode == "USER_NOT_FOUND" ? NotFound(body) : BadRequest(body);
    }
}
