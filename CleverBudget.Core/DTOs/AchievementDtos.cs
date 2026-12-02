namespace CleverBudget.Core.DTOs;

public class AchievementsOverviewDto
{
    public int Level { get; set; }
    public string LevelName { get; set; } = string.Empty;
    public int Points { get; set; }

    /// <summary>Nulo no nível máximo.</summary>
    public string? NextLevelName { get; set; }
    public int? PointsToNextLevel { get; set; }
    public decimal LevelProgressPercentage { get; set; }

    public int UnlockedCount { get; set; }
    public int TotalCount { get; set; }

    /// <summary>Conquistas desbloqueadas nesta consulta, para o app celebrar.</summary>
    public List<string> NewlyUnlocked { get; set; } = new();

    public List<AchievementDto> Achievements { get; set; } = new();
}

public class AchievementDto
{
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Icon { get; set; } = string.Empty;
    public int Points { get; set; }
    public int Current { get; set; }
    public int Target { get; set; }
    public decimal ProgressPercentage { get; set; }
    public bool Unlocked { get; set; }
    public DateTime? UnlockedAt { get; set; }
}
