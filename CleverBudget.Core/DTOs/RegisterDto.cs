namespace CleverBudget.Core.DTOs;

public class RegisterDto
{
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string ConfirmPassword { get; set; } = string.Empty;

    /// <summary>Moeda principal da conta (ISO 4217). Padrão: BRL.</summary>
    public string? BaseCurrency { get; set; }
}