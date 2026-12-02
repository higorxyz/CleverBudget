namespace CleverBudget.Core.DTOs;

public class AuthResponseDto
{
    public string Token { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }

    /// <summary>Use em POST /auth/refresh para obter um novo token de acesso sem pedir a senha.</summary>
    public string RefreshToken { get; set; } = string.Empty;
    public DateTime RefreshTokenExpiresAt { get; set; }
    public bool EmailConfirmed { get; set; }
}

public class AuthErrorResponse
{
    public bool Success { get; set; } = false;
    public string Message { get; set; } = string.Empty;
    public string? ErrorCode { get; set; }
}

public class AuthResult
{
    public bool Success { get; set; }
    public AuthResponseDto? Data { get; set; }
    public string? ErrorMessage { get; set; }
    public string? ErrorCode { get; set; }
}