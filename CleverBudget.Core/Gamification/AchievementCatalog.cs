namespace CleverBudget.Core.Gamification;

/// <summary>O que é medido para avaliar cada conquista.</summary>
public enum AchievementMetric
{
    TransactionCount,
    CustomCategoryCount,
    BudgetCount,
    GoalCount,
    RecurringCount,
    LongestDailyStreak,
    LongestBudgetKeeperStreak,
    LongestSavingStreak,
    EmailConfirmed,
    ProfilePhoto
}

public sealed record AchievementDefinition(
    string Code,
    string Title,
    string Description,
    string Icon,
    int Points,
    AchievementMetric Metric,
    int Target);

public sealed record LevelDefinition(int Level, string Name, int MinPoints);

/// <summary>Catálogo fixo de conquistas e níveis. Códigos são estáveis: não renomeie, só acrescente.</summary>
public static class AchievementCatalog
{
    public static readonly IReadOnlyList<AchievementDefinition> All =
    [
        new("first_transaction", "Primeiro passo", "Registre sua primeira transação.", "🌱", 10, AchievementMetric.TransactionCount, 1),
        new("transactions_50", "Hábito em formação", "Registre 50 transações.", "📒", 25, AchievementMetric.TransactionCount, 50),
        new("transactions_250", "Contador dedicado", "Registre 250 transações.", "📚", 50, AchievementMetric.TransactionCount, 250),
        new("transactions_1000", "Arquivista financeiro", "Registre 1.000 transações.", "🏛️", 100, AchievementMetric.TransactionCount, 1000),
        new("custom_category", "Do meu jeito", "Crie uma categoria personalizada.", "🏷️", 10, AchievementMetric.CustomCategoryCount, 1),
        new("custom_categories_5", "Organizador", "Crie 5 categorias personalizadas.", "🗂️", 20, AchievementMetric.CustomCategoryCount, 5),
        new("first_budget", "Limite definido", "Crie seu primeiro orçamento.", "🎯", 15, AchievementMetric.BudgetCount, 1),
        new("first_goal", "Olhando adiante", "Crie sua primeira meta.", "🏁", 15, AchievementMetric.GoalCount, 1),
        new("first_recurring", "No piloto automático", "Cadastre uma transação recorrente.", "🔁", 15, AchievementMetric.RecurringCount, 1),
        new("streak_7", "Semana em dia", "Registre transações em 7 dias seguidos.", "🔥", 30, AchievementMetric.LongestDailyStreak, 7),
        new("streak_30", "Mês impecável", "Registre transações em 30 dias seguidos.", "⚡", 80, AchievementMetric.LongestDailyStreak, 30),
        new("budget_keeper_1", "Dentro do combinado", "Feche um mês com todos os orçamentos dentro do limite.", "🛡️", 30, AchievementMetric.LongestBudgetKeeperStreak, 1),
        new("budget_keeper_3", "Disciplina de ferro", "Feche 3 meses seguidos com todos os orçamentos dentro do limite.", "🏆", 75, AchievementMetric.LongestBudgetKeeperStreak, 3),
        new("saver_1", "Sobrou dinheiro", "Feche um mês com mais receitas que despesas.", "💰", 20, AchievementMetric.LongestSavingStreak, 1),
        new("saver_6", "Poupador consistente", "Feche 6 meses seguidos com mais receitas que despesas.", "💎", 100, AchievementMetric.LongestSavingStreak, 6),
        new("email_confirmed", "Conta verificada", "Confirme seu e-mail.", "✉️", 10, AchievementMetric.EmailConfirmed, 1),
        new("profile_photo", "Cara nova", "Adicione uma foto de perfil.", "📸", 10, AchievementMetric.ProfilePhoto, 1)
    ];

    public static readonly IReadOnlyList<LevelDefinition> Levels =
    [
        new(1, "Iniciante", 0),
        new(2, "Organizado", 50),
        new(3, "Planejador", 150),
        new(4, "Estrategista", 300),
        new(5, "Mestre das Finanças", 450)
    ];

    public static LevelDefinition LevelFor(int points) => Levels.Last(l => points >= l.MinPoints);

    public static LevelDefinition? NextLevel(int points) => Levels.FirstOrDefault(l => l.MinPoints > points);
}
