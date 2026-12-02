using CleverBudget.Core.DTOs;

namespace CleverBudget.Core.Interfaces;

public interface IAchievementService
{
    /// <summary>Nível, pontos e progresso de cada conquista; registra as que acabaram de ser desbloqueadas.</summary>
    Task<AchievementsOverviewDto> GetAsync(string userId, CancellationToken cancellationToken = default);
}
