using CleverBudget.Core.Enums;
using CleverBudget.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CleverBudget.Tests.Infrastructure;

/// <summary>
/// Garante que as consultas mais sensíveis são traduzíveis para SQL do PostgreSQL.
/// Os demais testes usam EF InMemory, que avalia tudo em memória e não pegaria esse tipo de erro.
/// <c>ToQueryString()</c> só traduz — não abre conexão, então não precisa de banco.
/// </summary>
public class NpgsqlQueryTranslationTests : IDisposable
{
    private readonly AppDbContext _context = new(
        new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=translation_only;Username=x;Password=x")
            .Options);

    [Fact]
    public void GroupingByYearAndMonth_OnUtcConvertedDate_Translates()
    {
        var start = new DateTime(2026, 8, 1); // Kind = Unspecified, como chega da query string

        var sql = _context.Transactions
            .Where(t => t.UserId == "u" && t.Type == TransactionType.Expense && t.Date >= start)
            .GroupBy(t => new { t.CategoryId, t.Date.Year, t.Date.Month })
            .Select(g => new { g.Key.CategoryId, g.Key.Year, g.Key.Month, Total = g.Sum(x => x.Amount) })
            .ToQueryString();

        Assert.Contains("date_part", sql);
        Assert.Contains("GROUP BY", sql);
    }

    [Fact]
    public void BatchedBudgetTotals_Translate()
    {
        // Consulta única usada para calcular as métricas de vários orçamentos (BudgetService).
        var categoryIds = new List<int> { 1, 2, 3 };
        var start = new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

        var sql = _context.Transactions
            .Where(t => t.UserId == "u" && t.Type == TransactionType.Expense && categoryIds.Contains(t.CategoryId) && t.Date >= start && t.Date < end)
            .GroupBy(t => new { t.CategoryId, t.Date.Year, t.Date.Month })
            .Select(g => new { g.Key.CategoryId, g.Key.Year, g.Key.Month, Total = g.Sum(x => x.Amount), Count = g.Count(), Last = g.Max(x => x.Date) })
            .ToQueryString();

        Assert.Contains("max(", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ForecastQueries_Translate()
    {
        var start = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

        var totals = _context.Transactions
            .Where(t => t.UserId == "u" && t.Date >= start && t.Date < end)
            .GroupBy(t => new { t.CategoryId, t.Type, t.Date.Year, t.Date.Month })
            .Select(g => new { g.Key.CategoryId, g.Key.Type, g.Key.Year, g.Key.Month, Total = g.Sum(x => x.Amount) })
            .ToQueryString();

        var budgets = _context.Budgets
            .Where(b => b.UserId == "u" && (b.Year * 100 + b.Month) >= 202611 && (b.Year * 100 + b.Month) < 202702)
            .ToQueryString();

        Assert.Contains("GROUP BY", totals);
        Assert.Contains("* 100", budgets);
    }

    [Fact]
    public void AdminQueries_Translate()
    {
        var adminRoleId = "role";
        var now = DateTimeOffset.UtcNow;
        var term = "ana";

        var users = _context.Users
            .Where(u => (u.Email != null && u.Email.ToLower().Contains(term)) || u.FirstName.ToLower().Contains(term))
            .OrderByDescending(u => u.CreatedAt)
            .Select(u => new
            {
                u.Id,
                FullName = (u.FirstName + " " + u.LastName).Trim(),
                IsAdmin = _context.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == adminRoleId),
                TransactionCount = _context.Transactions.Count(t => t.UserId == u.Id),
                LastActivityAt = _context.Transactions.Where(t => t.UserId == u.Id).Max(t => (DateTime?)t.CreatedAt)
            })
            .ToQueryString();

        var locked = _context.Users.Where(u => u.LockoutEnd != null && u.LockoutEnd > now).ToQueryString();
        var active = _context.Transactions.Where(t => t.CreatedAt >= now.UtcDateTime).Select(t => t.UserId).Distinct().ToQueryString();

        Assert.Contains("EXISTS", users);
        Assert.Contains("LockoutEnd", locked);
        Assert.Contains("DISTINCT", active);
    }

    [Fact]
    public void ComparingDatePart_OnUtcConvertedDate_Translates()
    {
        var today = DateTime.UtcNow.Date;

        var sql = _context.FinancialInsights
            .Where(r => r.UserId == "u" && r.GeneratedAt.Date == today)
            .ToQueryString();

        Assert.Contains("date_trunc", sql);
    }

    [Fact]
    public void CaseInsensitiveSearch_Translates()
    {
        var term = "mercado";

        var sql = _context.Transactions
            .Where(t => t.Description.ToLower().Contains(term) || t.Category.Name.ToLower().Contains(term))
            .ToQueryString();

        Assert.Contains("lower(", sql);
    }

    [Theory]
    [InlineData(nameof(CleverBudget.Core.Entities.Transaction.Date))]
    [InlineData(nameof(CleverBudget.Core.Entities.Transaction.CreatedAt))]
    public void DateTimeProperties_ConvertUnspecifiedKindToUtc(string propertyName)
    {
        // Sem o conversor, o Npgsql recusaria DateTime "Unspecified" (ex.: vindo da query string) em colunas timestamptz.
        var property = _context.Model.FindEntityType(typeof(CleverBudget.Core.Entities.Transaction))!.FindProperty(propertyName)!;
        var converter = property.GetTypeMapping().Converter;

        Assert.NotNull(converter);
        var stored = (DateTime)converter!.ConvertToProvider(new DateTime(2026, 11, 5, 10, 30, 0, DateTimeKind.Unspecified))!;
        Assert.Equal(DateTimeKind.Utc, stored.Kind);
        Assert.Equal(new DateTime(2026, 11, 5, 10, 30, 0), stored);
        Assert.Equal("timestamp with time zone", property.GetColumnType());
    }

    [Fact]
    public void NullableDateTimeProperties_ConvertUnspecifiedKindToUtc()
    {
        var property = _context.Model.FindEntityType(typeof(CleverBudget.Core.Entities.RecurringTransaction))!
            .FindProperty(nameof(CleverBudget.Core.Entities.RecurringTransaction.EndDate))!;
        var converter = property.GetTypeMapping().Converter!;

        var stored = (DateTime?)converter.ConvertToProvider((DateTime?)new DateTime(2026, 12, 31));
        Assert.Equal(DateTimeKind.Utc, stored!.Value.Kind);
        Assert.Null(converter.ConvertToProvider(null));
    }

    public void Dispose() => _context.Dispose();
}
