using System;
using System.Collections.Generic;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using CleverBudget.Core.DTOs;
using CleverBudget.Core.Entities;
using CleverBudget.Core.Enums;
using CleverBudget.Core.Interfaces;
using CleverBudget.Core.Money;
using CleverBudget.Core.Options;
using CleverBudget.Infrastructure.Snapshots;
using CleverBudget.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CleverBudget.Infrastructure.Services;

public class BackupService : IBackupService
{
    private readonly AppDbContext _context;
    private readonly ILogger<BackupService> _logger;
    private readonly BackupOptions _options;
    private readonly IHostEnvironment _environment;
    private readonly TimeProvider _timeProvider;
    private readonly JsonSerializerOptions _serializerOptions;

    public BackupService(
        AppDbContext context,
        IOptions<BackupOptions> options,
        ILogger<BackupService> logger,
        IHostEnvironment environment,
        TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
        _context = context;
        _logger = logger;
        _options = options.Value;
        _environment = environment;
        _serializerOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = false,
            Converters = { new JsonStringEnumConverter() }
        };
    }

    public async Task<BackupResult> CreateBackupAsync(bool persistToDisk = true, CancellationToken cancellationToken = default)
    {
        var snapshot = new DatabaseSnapshot
        {
            Version = DatabaseSnapshot.CurrentVersion,
            GeneratedAtUtc = _timeProvider.GetUtcNow().UtcDateTime,
            Users = await _context.Users.AsNoTracking()
                .Select(u => new UserSnapshot
                {
                    Id = u.Id,
                    UserName = u.UserName,
                    NormalizedUserName = u.NormalizedUserName,
                    Email = u.Email,
                    NormalizedEmail = u.NormalizedEmail,
                    EmailConfirmed = u.EmailConfirmed,
                    PasswordHash = u.PasswordHash,
                    SecurityStamp = u.SecurityStamp,
                    ConcurrencyStamp = u.ConcurrencyStamp,
                    PhoneNumber = u.PhoneNumber,
                    PhoneNumberConfirmed = u.PhoneNumberConfirmed,
                    TwoFactorEnabled = u.TwoFactorEnabled,
                    LockoutEnd = u.LockoutEnd,
                    LockoutEnabled = u.LockoutEnabled,
                    AccessFailedCount = u.AccessFailedCount,
                    FirstName = u.FirstName,
                    LastName = u.LastName,
                    PhotoUrl = u.PhotoUrl,
                    BaseCurrency = u.BaseCurrency,
                    CreatedAt = u.CreatedAt
                })
                .ToListAsync(cancellationToken),
            Roles = await _context.Roles.AsNoTracking()
                .Select(r => new RoleSnapshot
                {
                    Id = r.Id,
                    Name = r.Name,
                    NormalizedName = r.NormalizedName,
                    ConcurrencyStamp = r.ConcurrencyStamp
                })
                .ToListAsync(cancellationToken),
            RoleClaims = await _context.RoleClaims.AsNoTracking()
                .Select(rc => new RoleClaimSnapshot
                {
                    Id = rc.Id,
                    RoleId = rc.RoleId,
                    ClaimType = rc.ClaimType,
                    ClaimValue = rc.ClaimValue
                })
                .ToListAsync(cancellationToken),
            UserClaims = await _context.UserClaims.AsNoTracking()
                .Select(uc => new UserClaimSnapshot
                {
                    Id = uc.Id,
                    UserId = uc.UserId,
                    ClaimType = uc.ClaimType,
                    ClaimValue = uc.ClaimValue
                })
                .ToListAsync(cancellationToken),
            UserLogins = await _context.UserLogins.AsNoTracking()
                .Select(ul => new UserLoginSnapshot
                {
                    LoginProvider = ul.LoginProvider,
                    ProviderKey = ul.ProviderKey,
                    ProviderDisplayName = ul.ProviderDisplayName,
                    UserId = ul.UserId
                })
                .ToListAsync(cancellationToken),
            UserTokens = await _context.UserTokens.AsNoTracking()
                .Select(ut => new UserTokenSnapshot
                {
                    UserId = ut.UserId,
                    LoginProvider = ut.LoginProvider,
                    Name = ut.Name,
                    Value = ut.Value
                })
                .ToListAsync(cancellationToken),
            UserRoles = await _context.UserRoles.AsNoTracking()
                .Select(ur => new UserRoleSnapshot
                {
                    UserId = ur.UserId,
                    RoleId = ur.RoleId
                })
                .ToListAsync(cancellationToken),
            Categories = await _context.Categories.AsNoTracking()
                .Select(c => new CategorySnapshot
                {
                    Id = c.Id,
                    UserId = c.UserId,
                    Name = c.Name,
                    Icon = c.Icon,
                    Color = c.Color,
                    IsDefault = c.IsDefault,
                    CreatedAt = c.CreatedAt,
                    Kind = c.Kind,
                    Segment = c.Segment,
                    Tags = c.Tags
                })
                .ToListAsync(cancellationToken),
            Transactions = await _context.Transactions.AsNoTracking()
                .Select(t => new TransactionSnapshot
                {
                    Id = t.Id,
                    UserId = t.UserId,
                    Amount = t.Amount,
                    Currency = t.Currency,
                    OriginalAmount = t.OriginalAmount,
                    ExchangeRate = t.ExchangeRate,
                    Type = t.Type,
                    Description = t.Description,
                    CategoryId = t.CategoryId,
                    Date = t.Date,
                    CreatedAt = t.CreatedAt
                })
                .ToListAsync(cancellationToken),
            Goals = await _context.Goals.AsNoTracking()
                .Select(g => new GoalSnapshot
                {
                    Id = g.Id,
                    UserId = g.UserId,
                    CategoryId = g.CategoryId,
                    TargetAmount = g.TargetAmount,
                    Month = g.Month,
                    Year = g.Year,
                    CreatedAt = g.CreatedAt
                })
                .ToListAsync(cancellationToken),
            Budgets = await _context.Budgets.AsNoTracking()
                .Select(b => new BudgetSnapshot
                {
                    Id = b.Id,
                    UserId = b.UserId,
                    CategoryId = b.CategoryId,
                    Amount = b.Amount,
                    Month = b.Month,
                    Year = b.Year,
                    AlertAt50Percent = b.AlertAt50Percent,
                    AlertAt80Percent = b.AlertAt80Percent,
                    AlertAt100Percent = b.AlertAt100Percent,
                    Alert50Sent = b.Alert50Sent,
                    Alert80Sent = b.Alert80Sent,
                    Alert100Sent = b.Alert100Sent,
                    CreatedAt = b.CreatedAt
                })
                .ToListAsync(cancellationToken),
            RecurringTransactions = await _context.RecurringTransactions.AsNoTracking()
                .Select(r => new RecurringTransactionSnapshot
                {
                    Id = r.Id,
                    UserId = r.UserId,
                    Amount = r.Amount,
                    Currency = r.Currency,
                    OriginalAmount = r.OriginalAmount,
                    Type = r.Type,
                    Description = r.Description,
                    CategoryId = r.CategoryId,
                    Frequency = r.Frequency,
                    StartDate = r.StartDate,
                    EndDate = r.EndDate,
                    DayOfMonth = r.DayOfMonth,
                    DayOfWeek = r.DayOfWeek,
                    IsActive = r.IsActive,
                    LastGeneratedDate = r.LastGeneratedDate,
                    CreatedAt = r.CreatedAt
                })
                .ToListAsync(cancellationToken),
            FinancialInsights = await _context.FinancialInsights.AsNoTracking()
                .Select(f => new FinancialInsightSnapshot
                {
                    Id = f.Id,
                    UserId = f.UserId,
                    Category = f.Category,
                    Severity = f.Severity,
                    Title = f.Title,
                    Summary = f.Summary,
                    Recommendation = f.Recommendation,
                    ImpactAmount = f.ImpactAmount,
                    BenchmarkAmount = f.BenchmarkAmount,
                    GeneratedAt = f.GeneratedAt,
                    StartDate = f.StartDate,
                    EndDate = f.EndDate,
                    CategoryId = f.CategoryId,
                    IncludeIncomeInsights = f.IncludeIncomeInsights,
                    IncludeExpenseInsights = f.IncludeExpenseInsights,
                    DataPointsJson = f.DataPointsJson
                })
                .ToListAsync(cancellationToken),
            UserAchievements = await _context.UserAchievements.AsNoTracking()
                .Select(a => new UserAchievementSnapshot { UserId = a.UserId, Code = a.Code, UnlockedAt = a.UnlockedAt })
                .ToListAsync(cancellationToken)
        };

        var fileName = $"cleverbudget-backup-{snapshot.GeneratedAtUtc:yyyyMMdd-HHmmss}.json";
        await using var memoryStream = new MemoryStream();
        await using (var gzipStream = new GZipStream(memoryStream, CompressionLevel.Optimal, leaveOpen: true))
        {
            await JsonSerializer.SerializeAsync(gzipStream, snapshot, _serializerOptions, cancellationToken);
        }

        memoryStream.Position = 0;
        var compressed = memoryStream.ToArray();
        string? storedPath = null;

        if (persistToDisk)
        {
            storedPath = await PersistToDiskAsync(fileName, compressed, cancellationToken);
            await PruneOldBackupsAsync(cancellationToken);
        }

        _logger.LogInformation("📦 Backup gerado com sucesso ({FileName})", fileName);
        return new BackupResult(fileName + ".gz", compressed, storedPath);
    }

    public async Task RestoreBackupAsync(Stream backupStream, CancellationToken cancellationToken = default)
    {
        if (backupStream == null || !backupStream.CanRead)
        {
            throw new ArgumentException("Backup inválido", nameof(backupStream));
        }

        await using var gzipStream = new GZipStream(backupStream, CompressionMode.Decompress, leaveOpen: true);
        var snapshot = await JsonSerializer.DeserializeAsync<DatabaseSnapshot>(gzipStream, _serializerOptions, cancellationToken);

        if (snapshot == null)
        {
            throw new InvalidOperationException("Arquivo de backup corrompido ou incompatível");
        }

        if (snapshot.Version > DatabaseSnapshot.CurrentVersion)
        {
            throw new InvalidOperationException($"Backup gerado por uma versão mais nova do CleverBudget (v{snapshot.Version}); atualize a aplicação antes de restaurar.");
        }

        if (snapshot.Version < DatabaseSnapshot.CurrentVersion)
        {
            _logger.LogInformation("Restaurando backup v{BackupVersion} (atual: v{CurrentVersion}); campos novos receberão valores padrão.", snapshot.Version, DatabaseSnapshot.CurrentVersion);
        }

        using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var restoreIdentityData = snapshot.Users.Count > 0
                || snapshot.Roles.Count > 0
                || snapshot.UserRoles.Count > 0
                || snapshot.UserClaims.Count > 0
                || snapshot.UserLogins.Count > 0
                || snapshot.UserTokens.Count > 0
                || snapshot.RoleClaims.Count > 0;

            if (!restoreIdentityData)
            {
                var requiredUserIds = snapshot.Categories.Select(c => c.UserId)
                    .Concat(snapshot.FinancialInsights.Select(f => f.UserId))
                    .Concat(snapshot.Budgets.Select(b => b.UserId))
                    .Concat(snapshot.Goals.Select(g => g.UserId))
                    .Concat(snapshot.RecurringTransactions.Select(r => r.UserId))
                    .Concat(snapshot.Transactions.Select(t => t.UserId))
                    .Where(id => !string.IsNullOrWhiteSpace(id))
                    .ToHashSet(StringComparer.Ordinal);

                if (requiredUserIds.Count > 0)
                {
                    var existingUserIds = await _context.Users
                        .Where(u => requiredUserIds.Contains(u.Id))
                        .Select(u => u.Id)
                        .ToListAsync(cancellationToken);

                    if (existingUserIds.Count != requiredUserIds.Count)
                    {
                        throw new InvalidOperationException("O backup não contém dados de identidade e o banco alvo não possui todas as contas referenciadas. Gere um novo backup com a versão atualizada antes de restaurar em um ambiente limpo.");
                    }
                }
            }

            await ClearExistingDataAsync(restoreIdentityData, cancellationToken);
            await InsertSnapshotAsync(snapshot, restoreIdentityData, cancellationToken);
            await ResetSequencesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            if (!restoreIdentityData)
            {
                _logger.LogWarning("⚠️ Backup restaurado sem dados de identidade. Contas existentes foram mantidas.");
            }

            _logger.LogInformation("✅ Backup restaurado com sucesso ({GeneratedAt})", snapshot.GeneratedAtUtc);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            _logger.LogError("❌ Falha ao restaurar backup. Transação revertida.");
            throw;
        }
    }

    private async Task<string?> PersistToDiskAsync(string fileName, byte[] content, CancellationToken cancellationToken)
    {
        var root = ResolveBackupPath();
        Directory.CreateDirectory(root);

        var fullPath = Path.Combine(root, fileName + ".gz");
        await File.WriteAllBytesAsync(fullPath, content, cancellationToken);
        return fullPath;
    }

    private string ResolveBackupPath()
    {
        if (Path.IsPathRooted(_options.RootPath))
        {
            return _options.RootPath;
        }

        return Path.Combine(_environment.ContentRootPath, _options.RootPath);
    }

    private Task PruneOldBackupsAsync(CancellationToken cancellationToken)
    {
        if (_options.RetentionDays <= 0)
        {
            return Task.CompletedTask;
        }

        var directory = ResolveBackupPath();
        if (!Directory.Exists(directory))
        {
            return Task.CompletedTask;
        }

        var threshold = _timeProvider.GetUtcNow().UtcDateTime.AddDays(-_options.RetentionDays);
        foreach (var file in Directory.GetFiles(directory, "cleverbudget-backup-*.json.gz"))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            var info = new FileInfo(file);
            if (info.CreationTimeUtc < threshold)
            {
                try
                {
                    info.Delete();
                    _logger.LogInformation("🧹 Backup antigo removido: {File}", info.Name);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Não foi possível remover backup antigo {File}", info.Name);
                }
            }
        }

        return Task.CompletedTask;
    }

    private async Task ClearExistingDataAsync(bool clearIdentityData, CancellationToken cancellationToken)
    {
        if (clearIdentityData)
        {
            _context.UserTokens.RemoveRange(_context.UserTokens);
            _context.UserLogins.RemoveRange(_context.UserLogins);
            _context.UserClaims.RemoveRange(_context.UserClaims);
            _context.UserRoles.RemoveRange(_context.UserRoles);
            _context.RoleClaims.RemoveRange(_context.RoleClaims);
        }

        _context.FinancialInsights.RemoveRange(_context.FinancialInsights);
        _context.UserAchievements.RemoveRange(_context.UserAchievements);
        _context.RefreshTokens.RemoveRange(_context.RefreshTokens);
        _context.Transactions.RemoveRange(_context.Transactions);
        _context.RecurringTransactions.RemoveRange(_context.RecurringTransactions);
        _context.Budgets.RemoveRange(_context.Budgets);
        _context.Goals.RemoveRange(_context.Goals);
        _context.Categories.RemoveRange(_context.Categories);

        if (clearIdentityData)
        {
            _context.Roles.RemoveRange(_context.Roles);
            _context.Users.RemoveRange(_context.Users);
        }

        await _context.SaveChangesAsync(cancellationToken);
    }

    private async Task InsertSnapshotAsync(DatabaseSnapshot snapshot, bool restoreIdentityData, CancellationToken cancellationToken)
    {
        if (restoreIdentityData && snapshot.Roles.Count > 0)
        {
            var roles = snapshot.Roles.Select(r => new IdentityRole
            {
                Id = r.Id,
                Name = r.Name,
                NormalizedName = r.NormalizedName,
                ConcurrencyStamp = r.ConcurrencyStamp
            }).ToList();

            _context.Roles.AddRange(roles);
        }

        if (restoreIdentityData && snapshot.Users.Count > 0)
        {
            var users = snapshot.Users.Select(u => new User
            {
                Id = u.Id,
                UserName = u.UserName,
                NormalizedUserName = u.NormalizedUserName,
                Email = u.Email,
                NormalizedEmail = u.NormalizedEmail,
                EmailConfirmed = u.EmailConfirmed,
                PasswordHash = u.PasswordHash,
                SecurityStamp = u.SecurityStamp,
                ConcurrencyStamp = u.ConcurrencyStamp,
                PhoneNumber = u.PhoneNumber,
                PhoneNumberConfirmed = u.PhoneNumberConfirmed,
                TwoFactorEnabled = u.TwoFactorEnabled,
                LockoutEnd = u.LockoutEnd,
                LockoutEnabled = u.LockoutEnabled,
                AccessFailedCount = u.AccessFailedCount,
                FirstName = u.FirstName,
                LastName = u.LastName,
                PhotoUrl = u.PhotoUrl,
                BaseCurrency = string.IsNullOrWhiteSpace(u.BaseCurrency) ? Currencies.Default : u.BaseCurrency,
                CreatedAt = u.CreatedAt
            }).ToList();

            _context.Users.AddRange(users);
        }

        if (restoreIdentityData && (snapshot.Roles.Count > 0 || snapshot.Users.Count > 0))
        {
            await _context.SaveChangesAsync(cancellationToken);
        }

        if (restoreIdentityData && snapshot.RoleClaims.Count > 0)
        {
            var roleClaims = snapshot.RoleClaims.Select(rc => new IdentityRoleClaim<string>
            {
                Id = rc.Id,
                RoleId = rc.RoleId,
                ClaimType = rc.ClaimType,
                ClaimValue = rc.ClaimValue
            }).ToList();

            _context.RoleClaims.AddRange(roleClaims);
        }

        if (restoreIdentityData && snapshot.UserClaims.Count > 0)
        {
            var userClaims = snapshot.UserClaims.Select(uc => new IdentityUserClaim<string>
            {
                Id = uc.Id,
                UserId = uc.UserId,
                ClaimType = uc.ClaimType,
                ClaimValue = uc.ClaimValue
            }).ToList();

            _context.UserClaims.AddRange(userClaims);
        }

        if (restoreIdentityData && snapshot.UserLogins.Count > 0)
        {
            var userLogins = snapshot.UserLogins.Select(ul => new IdentityUserLogin<string>
            {
                LoginProvider = ul.LoginProvider,
                ProviderKey = ul.ProviderKey,
                ProviderDisplayName = ul.ProviderDisplayName,
                UserId = ul.UserId
            }).ToList();

            _context.UserLogins.AddRange(userLogins);
        }

        if (restoreIdentityData && snapshot.UserTokens.Count > 0)
        {
            var userTokens = snapshot.UserTokens.Select(ut => new IdentityUserToken<string>
            {
                UserId = ut.UserId,
                LoginProvider = ut.LoginProvider,
                Name = ut.Name,
                Value = ut.Value
            }).ToList();

            _context.UserTokens.AddRange(userTokens);
        }

        if (restoreIdentityData && snapshot.UserRoles.Count > 0)
        {
            var userRoles = snapshot.UserRoles.Select(ur => new IdentityUserRole<string>
            {
                UserId = ur.UserId,
                RoleId = ur.RoleId
            }).ToList();

            _context.UserRoles.AddRange(userRoles);
        }

        if (restoreIdentityData && (snapshot.RoleClaims.Count > 0 || snapshot.UserClaims.Count > 0 || snapshot.UserLogins.Count > 0 || snapshot.UserTokens.Count > 0 || snapshot.UserRoles.Count > 0))
        {
            await _context.SaveChangesAsync(cancellationToken);
        }

        if (snapshot.Categories.Count > 0)
        {
            var categories = snapshot.Categories.Select(c => new Category
            {
                Id = c.Id,
                UserId = c.UserId,
                Name = c.Name,
                Icon = c.Icon,
                Color = c.Color,
                IsDefault = c.IsDefault,
                CreatedAt = c.CreatedAt,
                Kind = c.Kind,
                Segment = c.Segment,
                Tags = string.IsNullOrWhiteSpace(c.Tags) ? "[]" : c.Tags
            }).ToList();

            _context.Categories.AddRange(categories);
        }

        if (snapshot.Budgets.Count > 0)
        {
            var budgets = snapshot.Budgets.Select(b => new Budget
            {
                Id = b.Id,
                UserId = b.UserId,
                CategoryId = b.CategoryId,
                Amount = b.Amount,
                Month = b.Month,
                Year = b.Year,
                AlertAt50Percent = b.AlertAt50Percent,
                AlertAt80Percent = b.AlertAt80Percent,
                AlertAt100Percent = b.AlertAt100Percent,
                Alert50Sent = b.Alert50Sent,
                Alert80Sent = b.Alert80Sent,
                Alert100Sent = b.Alert100Sent,
                CreatedAt = b.CreatedAt
            }).ToList();

            _context.Budgets.AddRange(budgets);
        }

        if (snapshot.Goals.Count > 0)
        {
            var goals = snapshot.Goals.Select(g => new Goal
            {
                Id = g.Id,
                UserId = g.UserId,
                CategoryId = g.CategoryId,
                TargetAmount = g.TargetAmount,
                Month = g.Month,
                Year = g.Year,
                CreatedAt = g.CreatedAt
            }).ToList();

            _context.Goals.AddRange(goals);
        }

        if (snapshot.RecurringTransactions.Count > 0)
        {
            var recurring = snapshot.RecurringTransactions.Select(r => new RecurringTransaction
            {
                Id = r.Id,
                UserId = r.UserId,
                Amount = r.Amount,
                Currency = string.IsNullOrWhiteSpace(r.Currency) ? Currencies.Default : r.Currency,
                OriginalAmount = r.OriginalAmount ?? r.Amount,
                Type = r.Type,
                Description = r.Description,
                CategoryId = r.CategoryId,
                Frequency = r.Frequency,
                StartDate = r.StartDate,
                EndDate = r.EndDate,
                DayOfMonth = r.DayOfMonth,
                DayOfWeek = r.DayOfWeek,
                IsActive = r.IsActive,
                LastGeneratedDate = r.LastGeneratedDate,
                CreatedAt = r.CreatedAt
            }).ToList();

            _context.RecurringTransactions.AddRange(recurring);
        }

        if (snapshot.Transactions.Count > 0)
        {
            var transactions = snapshot.Transactions.Select(t => new Transaction
            {
                Id = t.Id,
                UserId = t.UserId,
                Amount = t.Amount,
                Currency = string.IsNullOrWhiteSpace(t.Currency) ? Currencies.Default : t.Currency,
                OriginalAmount = t.OriginalAmount ?? t.Amount,
                ExchangeRate = t.ExchangeRate ?? 1m,
                Type = t.Type,
                Description = t.Description,
                CategoryId = t.CategoryId,
                Date = t.Date,
                CreatedAt = t.CreatedAt
            }).ToList();

            _context.Transactions.AddRange(transactions);
        }

        if (snapshot.FinancialInsights.Count > 0)
        {
            var insights = snapshot.FinancialInsights.Select(f => new FinancialInsightRecord
            {
                Id = f.Id,
                UserId = f.UserId,
                Category = f.Category,
                Severity = f.Severity,
                Title = f.Title,
                Summary = f.Summary,
                Recommendation = f.Recommendation,
                ImpactAmount = f.ImpactAmount,
                BenchmarkAmount = f.BenchmarkAmount,
                GeneratedAt = f.GeneratedAt,
                StartDate = f.StartDate,
                EndDate = f.EndDate,
                CategoryId = f.CategoryId,
                IncludeIncomeInsights = f.IncludeIncomeInsights,
                IncludeExpenseInsights = f.IncludeExpenseInsights,
                DataPointsJson = f.DataPointsJson
            }).ToList();

            _context.FinancialInsights.AddRange(insights);
        }

        if (snapshot.UserAchievements.Count > 0)
        {
            _context.UserAchievements.AddRange(snapshot.UserAchievements.Select(a => new UserAchievement
            {
                UserId = a.UserId,
                Code = a.Code,
                UnlockedAt = a.UnlockedAt
            }));
        }

        await _context.SaveChangesAsync(cancellationToken);
    }

    private async Task ResetSequencesAsync(CancellationToken cancellationToken)
    {
        if (!_context.Database.IsNpgsql())
        {
            return;
        }

        var tables = new[]
        {
            "Categories", "Budgets", "Goals", "RecurringTransactions", "Transactions",
            "FinancialInsights", "UserAchievements", "AspNetRoleClaims", "AspNetUserClaims"
        };
        foreach (var table in tables)
        {
            var sql = $"SELECT setval(pg_get_serial_sequence('\"{table}\"','\"Id\"'), COALESCE((SELECT MAX(\"Id\") FROM \"{table}\"), 1))";
            await _context.Database.ExecuteSqlRawAsync(sql, cancellationToken);
        }
    }
}
