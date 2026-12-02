namespace CleverBudget.Core.DTOs;

/// <summary>Visão geral do sistema para administradores. Só números agregados, sem valores financeiros de ninguém.</summary>
public class AdminOverviewDto
{
    public AdminUserStatsDto Users { get; set; } = new();
    public AdminDataStatsDto Data { get; set; } = new();
    public AdminStorageDto Storage { get; set; } = new();
    public AdminRuntimeDto Runtime { get; set; } = new();
}

public class AdminUserStatsDto
{
    public int Total { get; set; }
    public int EmailConfirmed { get; set; }
    public int Admins { get; set; }
    public int NewLast7Days { get; set; }
    public int NewLast30Days { get; set; }

    /// <summary>Contas que registraram alguma transação nos últimos 30 dias.</summary>
    public int ActiveLast30Days { get; set; }

    public int CurrentlyLockedOut { get; set; }
}

public class AdminDataStatsDto
{
    public int Transactions { get; set; }
    public int TransactionsLast30Days { get; set; }
    public int Categories { get; set; }
    public int Budgets { get; set; }
    public int Goals { get; set; }
    public int ActiveRecurringTransactions { get; set; }
    public int StoredInsights { get; set; }
    public int ActiveSessions { get; set; }
}

public class AdminStorageDto
{
    /// <summary>Tamanho atual do banco (só disponível no PostgreSQL).</summary>
    public long? DatabaseSizeBytes { get; set; }

    /// <summary>Limite de armazenamento do plano (configurável em Admin__DatabaseSizeLimitMb; padrão: 512 MB do Neon Free).</summary>
    public long DatabaseSizeLimitBytes { get; set; }

    public decimal? UsagePercentage { get; set; }
}

public class AdminRuntimeDto
{
    public string Version { get; set; } = string.Empty;
    public string Environment { get; set; } = string.Empty;
    public DateTime StartedAt { get; set; }
    public double UptimeMinutes { get; set; }
    public DateTime ServerTimeUtc { get; set; }
}

/// <summary>Conta vista pelo administrador: dados de cadastro e atividade, sem valores financeiros.</summary>
public class AdminUserDto
{
    public string Id { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public bool EmailConfirmed { get; set; }
    public bool IsAdmin { get; set; }
    public DateTimeOffset? LockedOutUntil { get; set; }
    public int TransactionCount { get; set; }
    public DateTime? LastActivityAt { get; set; }
}

public class DeleteAccountDto
{
    /// <summary>Senha atual, para confirmar a exclusão.</summary>
    public string Password { get; set; } = string.Empty;
}
