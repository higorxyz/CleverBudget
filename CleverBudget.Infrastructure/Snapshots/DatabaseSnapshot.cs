using CleverBudget.Core.Enums;

namespace CleverBudget.Infrastructure.Snapshots;

// Formato serializado dos backups (.json.gz). Ao mudar campos, incremente CurrentVersion
// e mantenha a leitura de versões antigas.

internal sealed class DatabaseSnapshot
{
    /// <summary>
    /// v3: categorias com Kind/Segment/Tags, insights, multi-moeda e conquistas.
    /// Backups v2 continuam restauráveis (campos novos recebem valores padrão).
    /// </summary>
    public const int CurrentVersion = 3;

    public int Version { get; set; } = CurrentVersion;
    public DateTime GeneratedAtUtc { get; set; }
    public List<UserSnapshot> Users { get; set; } = new();
    public List<RoleSnapshot> Roles { get; set; } = new();
    public List<UserRoleSnapshot> UserRoles { get; set; } = new();
    public List<UserClaimSnapshot> UserClaims { get; set; } = new();
    public List<UserLoginSnapshot> UserLogins { get; set; } = new();
    public List<UserTokenSnapshot> UserTokens { get; set; } = new();
    public List<RoleClaimSnapshot> RoleClaims { get; set; } = new();
    public List<CategorySnapshot> Categories { get; set; } = new();
    public List<TransactionSnapshot> Transactions { get; set; } = new();
    public List<GoalSnapshot> Goals { get; set; } = new();
    public List<BudgetSnapshot> Budgets { get; set; } = new();
    public List<RecurringTransactionSnapshot> RecurringTransactions { get; set; } = new();
    public List<FinancialInsightSnapshot> FinancialInsights { get; set; } = new();
    public List<UserAchievementSnapshot> UserAchievements { get; set; } = new();
}

internal sealed class UserSnapshot
{
    public string Id { get; set; } = string.Empty;
    public string? UserName { get; set; }
    public string? NormalizedUserName { get; set; }
    public string? Email { get; set; }
    public string? NormalizedEmail { get; set; }
    public bool EmailConfirmed { get; set; }
    public string? PasswordHash { get; set; }
    public string? SecurityStamp { get; set; }
    public string? ConcurrencyStamp { get; set; }
    public string? PhoneNumber { get; set; }
    public bool PhoneNumberConfirmed { get; set; }
    public bool TwoFactorEnabled { get; set; }
    public DateTimeOffset? LockoutEnd { get; set; }
    public bool LockoutEnabled { get; set; }
    public int AccessFailedCount { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string? PhotoUrl { get; set; }
    public string? BaseCurrency { get; set; }
    public DateTime CreatedAt { get; set; }
}

internal sealed class RoleSnapshot
{
    public string Id { get; set; } = string.Empty;
    public string? Name { get; set; }
    public string? NormalizedName { get; set; }
    public string? ConcurrencyStamp { get; set; }
}

internal sealed class RoleClaimSnapshot
{
    public int Id { get; set; }
    public string RoleId { get; set; } = string.Empty;
    public string? ClaimType { get; set; }
    public string? ClaimValue { get; set; }
}

internal sealed class UserRoleSnapshot
{
    public string UserId { get; set; } = string.Empty;
    public string RoleId { get; set; } = string.Empty;
}

internal sealed class UserClaimSnapshot
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string? ClaimType { get; set; }
    public string? ClaimValue { get; set; }
}

internal sealed class UserLoginSnapshot
{
    public string LoginProvider { get; set; } = string.Empty;
    public string ProviderKey { get; set; } = string.Empty;
    public string? ProviderDisplayName { get; set; }
    public string UserId { get; set; } = string.Empty;
}

internal sealed class UserTokenSnapshot
{
    public string UserId { get; set; } = string.Empty;
    public string LoginProvider { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Value { get; set; }
}

internal sealed class CategorySnapshot
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Icon { get; set; }
    public string? Color { get; set; }
    public bool IsDefault { get; set; }
    public DateTime CreatedAt { get; set; }
    public CategoryKind Kind { get; set; } = CategoryKind.Essential;
    public string? Segment { get; set; }
    public string Tags { get; set; } = "[]";
}

internal sealed class TransactionSnapshot
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string? Currency { get; set; }
    public decimal? OriginalAmount { get; set; }
    public decimal? ExchangeRate { get; set; }
    public TransactionType Type { get; set; }
    public string Description { get; set; } = string.Empty;
    public int CategoryId { get; set; }
    public DateTime Date { get; set; }
    public DateTime CreatedAt { get; set; }
}

internal sealed class GoalSnapshot
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public int CategoryId { get; set; }
    public decimal TargetAmount { get; set; }
    public int Month { get; set; }
    public int Year { get; set; }
    public DateTime CreatedAt { get; set; }
}

internal sealed class BudgetSnapshot
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public int CategoryId { get; set; }
    public decimal Amount { get; set; }
    public int Month { get; set; }
    public int Year { get; set; }
    public bool AlertAt50Percent { get; set; }
    public bool AlertAt80Percent { get; set; }
    public bool AlertAt100Percent { get; set; }
    public bool Alert50Sent { get; set; }
    public bool Alert80Sent { get; set; }
    public bool Alert100Sent { get; set; }
    public DateTime CreatedAt { get; set; }
}

internal sealed class RecurringTransactionSnapshot
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string? Currency { get; set; }
    public decimal? OriginalAmount { get; set; }
    public TransactionType Type { get; set; }
    public string Description { get; set; } = string.Empty;
    public int CategoryId { get; set; }
    public RecurrenceFrequency Frequency { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public int? DayOfMonth { get; set; }
    public DayOfWeek? DayOfWeek { get; set; }
    public bool IsActive { get; set; }
    public DateTime? LastGeneratedDate { get; set; }
    public DateTime CreatedAt { get; set; }
}

internal sealed class FinancialInsightSnapshot
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public InsightCategory Category { get; set; }
    public InsightSeverity Severity { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string Recommendation { get; set; } = string.Empty;
    public decimal? ImpactAmount { get; set; }
    public decimal? BenchmarkAmount { get; set; }
    public DateTime GeneratedAt { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public int? CategoryId { get; set; }
    public bool IncludeIncomeInsights { get; set; }
    public bool IncludeExpenseInsights { get; set; }
    public string DataPointsJson { get; set; } = "[]";
}

internal sealed class UserAchievementSnapshot
{
    public string UserId { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public DateTime UnlockedAt { get; set; }
}
