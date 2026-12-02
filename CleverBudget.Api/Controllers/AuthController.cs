using System.Security.Claims;
using Asp.Versioning;
using CleverBudget.Api.Configuration;
using CleverBudget.Core.DTOs;
using CleverBudget.Core.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CleverBudget.Api.Controllers;

[ApiVersion("2.0")]
[ApiController]
[Route("api/v{version:apiVersion}/[controller]")]
[EnableRateLimiting(RateLimitingSettings.AuthPolicy)]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;

    public AuthController(IAuthService authService)
    {
        _authService = authService;
    }

    /// <summary>
    /// Registrar novo usuário. Envia o e-mail de boas-vindas com o link de confirmação.
    /// </summary>
    [HttpPost("register")]
    [ProducesResponseType(typeof(AuthResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Register([FromBody] RegisterDto registerDto)
    {
        var result = await _authService.RegisterAsync(registerDto);

        if (!result.Success)
            return BadRequest(new { message = result.ErrorMessage, errorCode = result.ErrorCode });

        return Ok(result.Data);
    }

    /// <summary>
    /// Login. Retorna o token de acesso (curto) e o refresh token (sessão de 30 dias).
    /// </summary>
    [HttpPost("login")]
    [ProducesResponseType(typeof(AuthResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Login([FromBody] LoginDto loginDto)
    {
        var result = await _authService.LoginAsync(loginDto);

        if (!result.Success)
            return Unauthorized(new { message = result.ErrorMessage, errorCode = result.ErrorCode });

        return Ok(result.Data);
    }

    /// <summary>
    /// Renova a sessão: troca o refresh token por um novo par de tokens. O refresh token antigo deixa de valer.
    /// </summary>
    [HttpPost("refresh")]
    [ProducesResponseType(typeof(AuthResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokenRequestDto request)
    {
        var result = await _authService.RefreshAsync(request.RefreshToken);

        if (!result.Success)
            return Unauthorized(new { message = result.ErrorMessage, errorCode = result.ErrorCode });

        return Ok(result.Data);
    }

    /// <summary>
    /// Logout: encerra a sessão do refresh token informado.
    /// </summary>
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout([FromBody] RefreshTokenRequestDto request)
    {
        await _authService.LogoutAsync(request.RefreshToken);
        return NoContent();
    }

    /// <summary>
    /// "Esqueci minha senha": envia um link de redefinição (válido por 2 horas) se o e-mail estiver cadastrado.
    /// A resposta é sempre 202, para não revelar quais e-mails têm conta.
    /// </summary>
    [HttpPost("forgot-password")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordDto dto)
    {
        await _authService.ForgotPasswordAsync(dto.Email);
        return Accepted(new { message = "Se o e-mail estiver cadastrado, você receberá um link para criar uma nova senha." });
    }

    /// <summary>
    /// Define uma nova senha usando o token recebido por e-mail. Encerra todas as sessões abertas.
    /// </summary>
    [HttpPost("reset-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordDto dto)
    {
        var result = await _authService.ResetPasswordAsync(dto);

        if (!result.Success)
            return BadRequest(new { message = result.ErrorMessage, errorCode = result.ErrorCode });

        return NoContent();
    }

    /// <summary>
    /// Confirma o e-mail com o token recebido por e-mail.
    /// </summary>
    [HttpPost("confirm-email")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ConfirmEmail([FromBody] ConfirmEmailDto dto)
    {
        var result = await _authService.ConfirmEmailAsync(dto.UserId, dto.Token);

        if (!result.Success)
            return BadRequest(new { message = result.ErrorMessage, errorCode = result.ErrorCode });

        return NoContent();
    }

    /// <summary>
    /// Reenvia o e-mail de confirmação para a conta autenticada.
    /// </summary>
    [Authorize]
    [HttpPost("resend-confirmation")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResendConfirmation()
    {
        var result = await _authService.ResendEmailConfirmationAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        if (!result.Success)
            return BadRequest(new { message = result.ErrorMessage, errorCode = result.ErrorCode });

        return Accepted(new { message = "E-mail de confirmação enviado." });
    }
}
