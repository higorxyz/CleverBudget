namespace CleverBudget.Core.Entities;

/// <summary>Registro de uma conquista desbloqueada. Depois de desbloqueada, nunca é removida.</summary>
public class UserAchievement
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public DateTime UnlockedAt { get; set; }

    public User User { get; set; } = null!;
}
