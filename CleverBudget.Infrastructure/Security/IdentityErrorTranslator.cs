using Microsoft.AspNetCore.Identity;

namespace CleverBudget.Infrastructure.Security;

/// <summary>Mensagens em português para os erros do ASP.NET Identity (cadastro, troca e redefinição de senha).</summary>
public static class IdentityErrorTranslator
{
    public static string Describe(IdentityError? error, int requiredLength, string passwordLabel = "A senha") =>
        error?.Code switch
        {
            "PasswordTooShort" => $"{passwordLabel} deve ter no mínimo {requiredLength} caracteres.",
            "PasswordRequiresNonAlphanumeric" => $"{passwordLabel} deve conter pelo menos um caractere especial (!@#$%^&*).",
            "PasswordRequiresDigit" => $"{passwordLabel} deve conter pelo menos um número (0-9).",
            "PasswordRequiresUpper" => $"{passwordLabel} deve conter pelo menos uma letra maiúscula (A-Z).",
            "PasswordRequiresLower" => $"{passwordLabel} deve conter pelo menos uma letra minúscula (a-z).",
            "PasswordMismatch" => "A senha atual está incorreta. Verifique e tente novamente.",
            "DuplicateUserName" or "DuplicateEmail" => "Este e-mail já está em uso. Tente fazer login ou use outro e-mail.",
            "InvalidEmail" => "O formato do e-mail é inválido. Por favor, digite um e-mail válido.",
            "InvalidToken" => "O link expirou ou já foi usado. Solicite um novo.",
            _ => error?.Description ?? "Não foi possível concluir a operação. Verifique os dados e tente novamente."
        };
}
