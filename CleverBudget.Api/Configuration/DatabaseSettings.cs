namespace CleverBudget.Api.Configuration;

public sealed class DatabaseSettings
{
    public const string SectionName = "Database";

    /// <summary>Aplica as migrations pendentes ao iniciar. Desligue para aplicar manualmente.</summary>
    public bool MigrateOnStartup { get; set; } = true;
}
