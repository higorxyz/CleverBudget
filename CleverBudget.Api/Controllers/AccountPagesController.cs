using System.Net;
using CleverBudget.Api.Configuration;
using CleverBudget.Core.DTOs;
using CleverBudget.Core.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CleverBudget.Api.Controllers;

/// <summary>
/// Páginas HTML mínimas para os links dos e-mails (confirmação e redefinição de senha), usadas enquanto
/// não há front-end. Ao configurar <c>Brevo:AppUrl</c>, os e-mails passam a apontar para o front-end.
/// </summary>
[ApiExplorerSettings(IgnoreApi = true)]
[Route("account")]
[EnableRateLimiting(RateLimitingSettings.AuthPolicy)]
public class AccountPagesController : Controller
{
    private readonly IAuthService _authService;

    public AccountPagesController(IAuthService authService)
    {
        _authService = authService;
    }

    [HttpGet("confirm-email")]
    public async Task<ContentResult> ConfirmEmail([FromQuery] string? userId, [FromQuery] string? token)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(token))
        {
            return Page("Link inválido", "<p>O link de confirmação está incompleto.</p>", HttpStatusCode.BadRequest);
        }

        var result = await _authService.ConfirmEmailAsync(userId, token);
        return result.Success
            ? Page("E-mail confirmado ✅", "<p>Pronto! Seu e-mail foi confirmado. Você já pode fechar esta página.</p>")
            : Page("Não foi possível confirmar", $"<p>{E(result.ErrorMessage)}</p><p>Faça login e peça um novo link de confirmação.</p>", HttpStatusCode.BadRequest);
    }

    [HttpGet("reset-password")]
    public ContentResult ResetPasswordForm([FromQuery] string? email, [FromQuery] string? token)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token))
        {
            return Page("Link inválido", "<p>O link de redefinição está incompleto.</p>", HttpStatusCode.BadRequest);
        }

        return Page("Criar nova senha", ResetForm(email, token, error: null));
    }

    [HttpPost("reset-password")]
    [Consumes("application/x-www-form-urlencoded")]
    public async Task<ContentResult> ResetPassword([FromForm] ResetPasswordDto dto)
    {
        var result = await _authService.ResetPasswordAsync(dto);

        return result.Success
            ? Page("Senha alterada ✅", "<p>Sua senha foi redefinida. Entre novamente no aplicativo com a nova senha.</p>")
            : Page("Criar nova senha", ResetForm(dto.Email, dto.Token, result.ErrorMessage), HttpStatusCode.BadRequest);
    }

    private static string ResetForm(string email, string token, string? error) => $"""
        {(error is null ? string.Empty : $"<p class='error'>{E(error)}</p>")}
        <form method='post' action='reset-password'>
            <input type='hidden' name='email' value='{E(email)}'>
            <input type='hidden' name='token' value='{E(token)}'>
            <label>Nova senha<input type='password' name='newPassword' minlength='8' required autocomplete='new-password'></label>
            <label>Confirme a nova senha<input type='password' name='confirmPassword' minlength='8' required autocomplete='new-password'></label>
            <p class='hint'>Mínimo de 8 caracteres, com letra maiúscula, minúscula e número.</p>
            <button type='submit'>Salvar nova senha</button>
        </form>
        """;

    private ContentResult Page(string title, string body, HttpStatusCode status = HttpStatusCode.OK)
    {
        Response.Headers["Cache-Control"] = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; form-action 'self'";

        return new ContentResult
        {
            StatusCode = (int)status,
            ContentType = "text/html; charset=utf-8",
            Content = $$"""
                <!doctype html>
                <html lang='pt-BR'>
                <head>
                    <meta charset='utf-8'>
                    <meta name='viewport' content='width=device-width, initial-scale=1'>
                    <meta name='robots' content='noindex'>
                    <title>{{E(title)}} · CleverBudget</title>
                    <style>
                        body { font-family: system-ui, sans-serif; background: #f4f8fb; margin: 0; padding: 48px 16px; color: #1f2933; }
                        main { max-width: 420px; margin: 0 auto; background: #fff; border-radius: 12px; padding: 32px; box-shadow: 0 2px 8px #0001; }
                        h1 { font-size: 1.4rem; color: #4A90E2; margin-top: 0; }
                        label { display: block; margin: 16px 0 4px; font-weight: 600; }
                        input { display: block; width: 100%; box-sizing: border-box; padding: 10px; margin-top: 6px; border: 1px solid #cbd2d9; border-radius: 6px; font-size: 1rem; }
                        button { margin-top: 20px; width: 100%; padding: 12px; background: #4A90E2; color: #fff; border: 0; border-radius: 6px; font-size: 1rem; font-weight: 600; cursor: pointer; }
                        .error { color: #c0392b; font-weight: 600; }
                        .hint { color: #616e7c; font-size: .85rem; }
                    </style>
                </head>
                <body><main><h1>{{E(title)}}</h1>{{body}}</main></body>
                </html>
                """
        };
    }

    private static string E(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
}
