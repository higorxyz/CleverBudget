namespace CleverBudget.Core.DTOs;

public class RefreshTokenRequestDto
{
    public string RefreshToken { get; set; } = string.Empty;
}

public class ForgotPasswordDto
{
    public string Email { get; set; } = string.Empty;
}

public class ResetPasswordDto
{
    public string Email { get; set; } = string.Empty;

    /// <summary>Token recebido no link do e-mail (já no formato seguro para URL).</summary>
    public string Token { get; set; } = string.Empty;

    public string NewPassword { get; set; } = string.Empty;
    public string ConfirmPassword { get; set; } = string.Empty;
}

public class ConfirmEmailDto
{
    public string UserId { get; set; } = string.Empty;

    /// <summary>Token recebido no link do e-mail (já no formato seguro para URL).</summary>
    public string Token { get; set; } = string.Empty;
}
