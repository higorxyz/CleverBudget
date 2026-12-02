namespace CleverBudget.Core.Options;

/// <summary>
/// Define quais contas recebem o papel <see cref="RoleName"/>.
/// Em variáveis de ambiente use <c>Admin__Emails</c> com e-mails separados por vírgula.
/// </summary>
public sealed class AdminOptions
{
    public const string SectionName = "Admin";
    public const string RoleName = "Admin";
    public const string PolicyName = "AdminOnly";

    public string Emails { get; set; } = string.Empty;

    /// <summary>Limite de armazenamento do banco exibido no painel admin (Neon Free: 512 MB).</summary>
    public int DatabaseSizeLimitMb { get; set; } = 512;

    public IReadOnlySet<string> GetEmails() =>
        Emails
            .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public bool IsAdminEmail(string? email) =>
        !string.IsNullOrWhiteSpace(email) && GetEmails().Contains(email);
}
