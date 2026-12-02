namespace CleverBudget.Core.Entities;

/// <summary>
/// Refresh token de sessão. Só o hash SHA-256 é guardado: um vazamento do banco não expõe sessões.
/// Tokens da mesma <see cref="FamilyId"/> descendem do mesmo login; reutilizar um token já trocado
/// indica roubo e revoga a família inteira.
/// </summary>
public class RefreshToken
{
    public Guid Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string TokenHash { get; set; } = string.Empty;
    public Guid FamilyId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public Guid? ReplacedByTokenId { get; set; }

    public User User { get; set; } = null!;

    public bool IsActive(DateTime now) => RevokedAt is null && ExpiresAt > now;
}
