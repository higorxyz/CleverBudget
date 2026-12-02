using CleverBudget.Core.Entities;
using CleverBudget.Core.Enums;
using CleverBudget.Core.Money;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CleverBudget.Infrastructure.Data;

public class AppDbContext : IdentityDbContext<User>, IDataProtectionKeyContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Transaction> Transactions { get; set; }
    public DbSet<Category> Categories { get; set; }
    public DbSet<Goal> Goals { get; set; }
    public DbSet<RecurringTransaction> RecurringTransactions { get; set; }
    public DbSet<Budget> Budgets { get; set; }
    public DbSet<FinancialInsightRecord> FinancialInsights { get; set; }
    public DbSet<DataProtectionKey> DataProtectionKeys { get; set; }
    public DbSet<RefreshToken> RefreshTokens { get; set; }
    public DbSet<UserAchievement> UserAchievements { get; set; }
    public DbSet<CurrencyRate> CurrencyRates { get; set; }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);

        // O PostgreSQL ("timestamp with time zone") só aceita DateTime em UTC.
        // Datas vindas da API sem fuso (ex.: "2025-11-05") são tratadas como UTC.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Transaction>(entity =>
        {
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Amount).HasPrecision(18, 2);
            entity.Property(t => t.Currency).HasMaxLength(3).IsRequired().HasDefaultValue(Currencies.Default);
            entity.Property(t => t.OriginalAmount).HasPrecision(18, 2);
            entity.Property(t => t.ExchangeRate).HasPrecision(18, 8).HasDefaultValue(1m);
            entity.Property(t => t.Description).HasMaxLength(500).IsRequired();
            entity.Property(t => t.Date).IsRequired();
            entity.Property(t => t.CreatedAt).IsRequired();

            entity.HasOne(t => t.User)
                .WithMany(u => u.Transactions)
                .HasForeignKey(t => t.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(t => t.Category)
                .WithMany(c => c.Transactions)
                .HasForeignKey(t => t.CategoryId)
                .OnDelete(DeleteBehavior.NoAction);

            entity.HasIndex(t => new { t.UserId, t.Date });
            entity.HasIndex(t => new { t.UserId, t.CategoryId, t.Date });
        });

        modelBuilder.Entity<Category>(entity =>
        {
            entity.HasKey(c => c.Id);
            entity.Property(c => c.Name).HasMaxLength(100).IsRequired();
            entity.Property(c => c.Icon).HasMaxLength(50);
            entity.Property(c => c.Color).HasMaxLength(20);
            entity.Property(c => c.CreatedAt).IsRequired();
            entity.Property(c => c.Kind)
                .HasConversion<string>()
                .HasMaxLength(30)
                .HasDefaultValue(CategoryKind.Essential);
            entity.Property(c => c.Segment).HasMaxLength(120);
            entity.Property(c => c.Tags)
                .HasColumnType("text")
                .HasDefaultValue("[]");

            entity.HasOne(c => c.User)
                .WithMany(u => u.Categories)
                .HasForeignKey(c => c.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(c => new { c.UserId, c.Name });
        });

        modelBuilder.Entity<Goal>(entity =>
        {
            entity.HasKey(g => g.Id);
            entity.Property(g => g.TargetAmount).HasPrecision(18, 2);
            entity.Property(g => g.CreatedAt).IsRequired();

            entity.HasOne(g => g.User)
                .WithMany(u => u.Goals)
                .HasForeignKey(g => g.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(g => g.Category)
                .WithMany(c => c.Goals)
                .HasForeignKey(g => g.CategoryId)
                .OnDelete(DeleteBehavior.NoAction);

            entity.HasIndex(g => new { g.UserId, g.Year, g.Month });
        });

        modelBuilder.Entity<RecurringTransaction>(entity =>
        {
            entity.HasKey(r => r.Id);
            entity.Property(r => r.Amount).HasPrecision(18, 2);
            entity.Property(r => r.Currency).HasMaxLength(3).IsRequired().HasDefaultValue(Currencies.Default);
            entity.Property(r => r.OriginalAmount).HasPrecision(18, 2);
            entity.Property(r => r.Description).HasMaxLength(500).IsRequired();
            entity.Property(r => r.StartDate).IsRequired();
            entity.Property(r => r.CreatedAt).IsRequired();

            entity.HasOne(r => r.User)
                .WithMany()
                .HasForeignKey(r => r.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(r => r.Category)
                .WithMany()
                .HasForeignKey(r => r.CategoryId)
                .OnDelete(DeleteBehavior.NoAction);

            entity.HasIndex(r => new { r.UserId, r.IsActive });
        });

        modelBuilder.Entity<Budget>(entity =>
        {
            entity.HasKey(b => b.Id);
            entity.Property(b => b.Amount).HasPrecision(18, 2);
            entity.Property(b => b.Month).IsRequired();
            entity.Property(b => b.Year).IsRequired();
            entity.Property(b => b.CreatedAt).IsRequired();

            entity.HasOne(b => b.User)
                .WithMany()
                .HasForeignKey(b => b.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(b => b.Category)
                .WithMany()
                .HasForeignKey(b => b.CategoryId)
                .OnDelete(DeleteBehavior.NoAction);

            entity.HasIndex(b => new { b.UserId, b.CategoryId, b.Month, b.Year })
                .IsUnique();
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.Property(u => u.FirstName).HasMaxLength(100);
            entity.Property(u => u.LastName).HasMaxLength(100);
            entity.Property(u => u.PhotoUrl).HasMaxLength(500);
            entity.Property(u => u.BaseCurrency).HasMaxLength(3).IsRequired().HasDefaultValue(Currencies.Default);
            entity.Property(u => u.CreatedAt).IsRequired();
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.HasKey(t => t.Id);
            entity.Property(t => t.TokenHash).HasMaxLength(64).IsRequired();
            entity.HasIndex(t => t.TokenHash).IsUnique();
            entity.HasIndex(t => new { t.UserId, t.ExpiresAt });
            entity.HasIndex(t => t.FamilyId);

            entity.HasOne(t => t.User)
                .WithMany()
                .HasForeignKey(t => t.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CurrencyRate>(entity =>
        {
            entity.HasKey(r => r.Id);
            entity.Property(r => r.BaseCurrency).HasMaxLength(3).IsRequired();
            entity.Property(r => r.QuoteCurrency).HasMaxLength(3).IsRequired();
            entity.Property(r => r.Rate).HasPrecision(18, 8);
            entity.HasIndex(r => new { r.Date, r.BaseCurrency, r.QuoteCurrency }).IsUnique();
        });

        modelBuilder.Entity<UserAchievement>(entity =>
        {
            entity.HasKey(a => a.Id);
            entity.Property(a => a.Code).HasMaxLength(50).IsRequired();
            entity.HasIndex(a => new { a.UserId, a.Code }).IsUnique();

            entity.HasOne(a => a.User)
                .WithMany()
                .HasForeignKey(a => a.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<FinancialInsightRecord>(entity =>
        {
            entity.HasKey(f => f.Id);
            entity.Property(f => f.Title).HasMaxLength(200).IsRequired();
            entity.Property(f => f.Summary).HasMaxLength(1000);
            entity.Property(f => f.Recommendation).HasMaxLength(1500);
            entity.Property(f => f.DataPointsJson).HasColumnType("text").IsRequired();
            entity.Property(f => f.ImpactAmount).HasPrecision(18, 2);
            entity.Property(f => f.BenchmarkAmount).HasPrecision(18, 2);
            entity.Property(f => f.Category).HasConversion<string>().HasMaxLength(50);
            entity.Property(f => f.Severity).HasConversion<string>().HasMaxLength(20);

            entity.HasOne(f => f.User)
                .WithMany()
                .HasForeignKey(f => f.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(f => new { f.UserId, f.GeneratedAt });
            entity.HasIndex(f => new { f.UserId, f.Category, f.Severity });
        });
    }

    private sealed class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
    {
        public UtcDateTimeConverter()
            : base(v => ToUtc(v), v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
        {
        }
    }

    private sealed class NullableUtcDateTimeConverter : ValueConverter<DateTime?, DateTime?>
    {
        public NullableUtcDateTimeConverter()
            : base(
                v => v.HasValue ? ToUtc(v.Value) : v,
                v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v)
        {
        }
    }

    internal static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
