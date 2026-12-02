using CleverBudget.Core.DTOs;

namespace CleverBudget.Core.Interfaces;

public interface IAuthService
{
    Task<AuthResult> RegisterAsync(RegisterDto registerDto);
    Task<AuthResult> LoginAsync(LoginDto loginDto);

    /// <summary>Troca um refresh token válido por um novo par de tokens.</summary>
    Task<AuthResult> RefreshAsync(string refreshToken);

    /// <summary>Encerra a sessão do refresh token informado.</summary>
    Task LogoutAsync(string refreshToken);

    /// <summary>
    /// Envia o e-mail de redefinição se a conta existir. Nunca informa se o e-mail está cadastrado.
    /// </summary>
    Task ForgotPasswordAsync(string email);

    Task<OperationResult> ResetPasswordAsync(ResetPasswordDto dto);

    Task<OperationResult> ConfirmEmailAsync(string userId, string encodedToken);

    Task<OperationResult> ResendEmailConfirmationAsync(string userId);
}
