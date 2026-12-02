using CleverBudget.Core.Common;
using CleverBudget.Core.DTOs;
using CleverBudget.Core.Entities;
using CleverBudget.Core.Interfaces;
using CleverBudget.Core.Options;
using CleverBudget.Infrastructure.Data;
using CleverBudget.Infrastructure.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CleverBudget.Infrastructure.Services;

/// <summary>
/// Operações do painel admin. Por princípio, nada aqui expõe valores financeiros de usuários:
/// apenas contagens, datas de atividade e dados de cadastro.
/// </summary>
public class AdminService : IAdminService
{
    private readonly AppDbContext _context;
    private readonly UserManager<User> _userManager;
    private readonly IRefreshTokenService _refreshTokens;
    private readonly AdminOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AdminService> _logger;

    public AdminService(
        AppDbContext context,
        UserManager<User> userManager,
        IRefreshTokenService refreshTokens,
        IOptions<AdminOptions> options,
        TimeProvider timeProvider,
        ILogger<AdminService> logger)
    {
        _context = context;
        _userManager = userManager;
        _refreshTokens = refreshTokens;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<AdminOverviewDto> GetOverviewAsync(CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var nowOffset = _timeProvider.GetUtcNow();
        var last7 = now.AddDays(-7);
        var last30 = now.AddDays(-30);

        var adminRoleId = await _context.Roles
            .Where(r => r.Name == AdminOptions.RoleName)
            .Select(r => r.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var overview = new AdminOverviewDto
        {
            Users = new AdminUserStatsDto
            {
                Total = await _context.Users.CountAsync(cancellationToken),
                EmailConfirmed = await _context.Users.CountAsync(u => u.EmailConfirmed, cancellationToken),
                Admins = adminRoleId is null ? 0 : await _context.UserRoles.CountAsync(ur => ur.RoleId == adminRoleId, cancellationToken),
                NewLast7Days = await _context.Users.CountAsync(u => u.CreatedAt >= last7, cancellationToken),
                NewLast30Days = await _context.Users.CountAsync(u => u.CreatedAt >= last30, cancellationToken),
                ActiveLast30Days = await _context.Transactions
                    .Where(t => t.CreatedAt >= last30)
                    .Select(t => t.UserId)
                    .Distinct()
                    .CountAsync(cancellationToken),
                CurrentlyLockedOut = await _context.Users.CountAsync(u => u.LockoutEnd != null && u.LockoutEnd > nowOffset, cancellationToken)
            },
            Data = new AdminDataStatsDto
            {
                Transactions = await _context.Transactions.CountAsync(cancellationToken),
                TransactionsLast30Days = await _context.Transactions.CountAsync(t => t.CreatedAt >= last30, cancellationToken),
                Categories = await _context.Categories.CountAsync(cancellationToken),
                Budgets = await _context.Budgets.CountAsync(cancellationToken),
                Goals = await _context.Goals.CountAsync(cancellationToken),
                ActiveRecurringTransactions = await _context.RecurringTransactions.CountAsync(r => r.IsActive, cancellationToken),
                StoredInsights = await _context.FinancialInsights.CountAsync(cancellationToken),
                ActiveSessions = await _context.RefreshTokens.CountAsync(t => t.RevokedAt == null && t.ExpiresAt > now, cancellationToken)
            },
            Storage = await GetStorageAsync(cancellationToken)
        };

        return overview;
    }

    public async Task<PagedResult<AdminUserDto>> GetUsersAsync(int page, int pageSize, string? search, CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _context.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(u =>
                (u.Email != null && u.Email.ToLower().Contains(term)) ||
                u.FirstName.ToLower().Contains(term) ||
                u.LastName.ToLower().Contains(term));
        }

        var total = await query.CountAsync(cancellationToken);

        var adminRoleId = await _context.Roles
            .Where(r => r.Name == AdminOptions.RoleName)
            .Select(r => r.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var items = await query
            .OrderByDescending(u => u.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(u => new AdminUserDto
            {
                Id = u.Id,
                Email = u.Email ?? string.Empty,
                FullName = (u.FirstName + " " + u.LastName).Trim(),
                CreatedAt = u.CreatedAt,
                EmailConfirmed = u.EmailConfirmed,
                IsAdmin = adminRoleId != null && _context.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == adminRoleId),
                LockedOutUntil = u.LockoutEnd,
                TransactionCount = _context.Transactions.Count(t => t.UserId == u.Id),
                LastActivityAt = _context.Transactions.Where(t => t.UserId == u.Id).Max(t => (DateTime?)t.CreatedAt)
            })
            .ToListAsync(cancellationToken);

        var now = _timeProvider.GetUtcNow();
        foreach (var item in items.Where(i => i.LockedOutUntil <= now))
        {
            item.LockedOutUntil = null;
        }

        return new PagedResult<AdminUserDto>(items, page, pageSize, total);
    }

    public async Task<OperationResult> UnlockUserAsync(string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return OperationResult.FailureResult("Usuário não encontrado.", "USER_NOT_FOUND");
        }

        await _userManager.SetLockoutEndDateAsync(user, null);
        await _userManager.ResetAccessFailedCountAsync(user);
        _logger.LogInformation("Conta {UserId} desbloqueada por um administrador.", userId);
        return OperationResult.SuccessResult();
    }

    public async Task<OperationResult> RevokeSessionsAsync(string userId)
    {
        if (await _userManager.FindByIdAsync(userId) is null)
        {
            return OperationResult.FailureResult("Usuário não encontrado.", "USER_NOT_FOUND");
        }

        await _refreshTokens.RevokeAllAsync(userId);
        _logger.LogInformation("Sessões da conta {UserId} revogadas por um administrador.", userId);
        return OperationResult.SuccessResult();
    }

    private async Task<AdminStorageDto> GetStorageAsync(CancellationToken cancellationToken)
    {
        var limit = _options.DatabaseSizeLimitMb * 1024L * 1024L;
        long? size = null;

        if (_context.Database.IsNpgsql())
        {
            size = await _context.Database
                .SqlQueryRaw<long>("SELECT pg_database_size(current_database()) AS \"Value\"")
                .SingleAsync(cancellationToken);
        }

        return new AdminStorageDto
        {
            DatabaseSizeBytes = size,
            DatabaseSizeLimitBytes = limit,
            UsagePercentage = size.HasValue && limit > 0 ? Math.Round(size.Value * 100m / limit, 1) : null
        };
    }
}
