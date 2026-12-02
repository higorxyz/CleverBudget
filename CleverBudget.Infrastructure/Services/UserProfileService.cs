using CleverBudget.Core.DTOs;
using CleverBudget.Core.Entities;
using CleverBudget.Core.Exceptions;
using CleverBudget.Core.Interfaces;
using CleverBudget.Core.Money;
using Microsoft.EntityFrameworkCore;
using CleverBudget.Infrastructure.Data;
using CleverBudget.Infrastructure.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace CleverBudget.Infrastructure.Services;

public class UserProfileService : IUserProfileService
{
    private readonly UserManager<User> _userManager;
    private readonly IRefreshTokenService _refreshTokens;
    private readonly AppDbContext _context;
    private readonly IExchangeRateService _exchangeRates;
    private readonly ILogger<UserProfileService> _logger;

    public UserProfileService(
        UserManager<User> userManager,
        IRefreshTokenService refreshTokens,
        AppDbContext context,
        IExchangeRateService exchangeRates,
        ILogger<UserProfileService> logger)
    {
        _exchangeRates = exchangeRates;
        _userManager = userManager;
        _refreshTokens = refreshTokens;
        _context = context;
        _logger = logger;
    }

    /// <summary>
    /// Troca a moeda principal. Só é permitido com a conta vazia: transações, orçamentos e metas
    /// já gravados estão na moeda antiga e não são reconvertidos.
    /// </summary>
    public async Task<OperationResult> ChangeBaseCurrencyAsync(string userId, string currency)
    {
        var normalized = Currencies.Normalize(currency);
        if (!await _exchangeRates.IsSupportedAsync(normalized))
        {
            return OperationResult.FailureResult($"A moeda '{normalized}' não é suportada.", "UNSUPPORTED_CURRENCY");
        }

        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user == null)
        {
            return OperationResult.FailureResult("Usuário não encontrado.", "USER_NOT_FOUND");
        }

        if (user.BaseCurrency == normalized)
        {
            return OperationResult.SuccessResult();
        }

        var hasData = await _context.Transactions.AnyAsync(t => t.UserId == userId)
            || await _context.RecurringTransactions.AnyAsync(r => r.UserId == userId)
            || await _context.Budgets.AnyAsync(b => b.UserId == userId)
            || await _context.Goals.AnyAsync(g => g.UserId == userId);

        if (hasData)
        {
            return OperationResult.FailureResult(new BaseCurrencyLockedException().Message, "BASE_CURRENCY_LOCKED");
        }

        user.BaseCurrency = normalized;
        await _context.SaveChangesAsync();
        return OperationResult.SuccessResult();
    }

    /// <summary>
    /// Exclui a conta e todos os dados do usuário (direito de eliminação da LGPD). Exige a senha atual.
    /// </summary>
    public async Task<OperationResult> DeleteAccountAsync(string userId, string password)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
        {
            return OperationResult.FailureResult("Usuário não encontrado.", "USER_NOT_FOUND");
        }

        if (!await _userManager.CheckPasswordAsync(user, password))
        {
            return OperationResult.FailureResult("Senha incorreta. A conta não foi excluída.", "INVALID_PASSWORD");
        }

        // Remove os dados explicitamente, na ordem das dependências, antes do usuário.
        _context.Transactions.RemoveRange(_context.Transactions.Where(t => t.UserId == userId));
        _context.RecurringTransactions.RemoveRange(_context.RecurringTransactions.Where(r => r.UserId == userId));
        _context.Budgets.RemoveRange(_context.Budgets.Where(b => b.UserId == userId));
        _context.Goals.RemoveRange(_context.Goals.Where(g => g.UserId == userId));
        _context.FinancialInsights.RemoveRange(_context.FinancialInsights.Where(f => f.UserId == userId));
        _context.UserAchievements.RemoveRange(_context.UserAchievements.Where(a => a.UserId == userId));
        _context.RefreshTokens.RemoveRange(_context.RefreshTokens.Where(t => t.UserId == userId));
        await _context.SaveChangesAsync();

        _context.Categories.RemoveRange(_context.Categories.Where(c => c.UserId == userId));
        await _context.SaveChangesAsync();

        var result = await _userManager.DeleteAsync(user);
        if (!result.Succeeded)
        {
            _logger.LogError("Falha ao excluir a conta {UserId}: {Errors}", userId, string.Join(", ", result.Errors.Select(e => e.Code)));
            return OperationResult.FailureResult("Não foi possível excluir a conta. Tente novamente.", "DELETE_ACCOUNT_FAILED");
        }

        _logger.LogInformation("Conta {UserId} excluída pelo próprio usuário.", userId);
        return OperationResult.SuccessResult();
    }

    public async Task<UserProfileDto?> GetProfileAsync(string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
        {
            _logger.LogWarning("User not found: {UserId}", userId);
            return null;
        }

        return new UserProfileDto
        {
            Id = user.Id,
            FirstName = user.FirstName,
            LastName = user.LastName,
            Email = user.Email ?? string.Empty,
            PhotoUrl = user.PhotoUrl,
            EmailConfirmed = user.EmailConfirmed,
            BaseCurrency = user.BaseCurrency,
            CreatedAt = user.CreatedAt
        };
    }

    public async Task<bool> UpdateProfileAsync(string userId, UpdateProfileDto dto)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
        {
            _logger.LogWarning("User not found: {UserId}", userId);
            return false;
        }

        user.FirstName = dto.FirstName;
        user.LastName = dto.LastName;

        var result = await _userManager.UpdateAsync(user);
        
        if (result.Succeeded)
        {
            _logger.LogInformation("Profile updated for user: {UserId}", userId);
            return true;
        }

        _logger.LogError("Failed to update profile for user {UserId}: {Errors}", 
            userId, string.Join(", ", result.Errors.Select(e => e.Description)));
        return false;
    }

    public async Task<OperationResult> ChangePasswordAsync(string userId, ChangePasswordDto dto)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
        {
            _logger.LogWarning("User not found: {UserId}", userId);
            return OperationResult.FailureResult(
                "Usuário não encontrado.",
                "USER_NOT_FOUND"
            );
        }

        // Validar se as senhas conferem
        if (dto.NewPassword != dto.ConfirmPassword)
        {
            _logger.LogWarning("Password confirmation mismatch for user: {UserId}", userId);
            return OperationResult.FailureResult(
                "A nova senha e a confirmação não conferem. Por favor, digite a mesma senha nos dois campos.",
                "PASSWORD_MISMATCH"
            );
        }

        var result = await _userManager.ChangePasswordAsync(user, dto.CurrentPassword, dto.NewPassword);
        
        if (result.Succeeded)
        {
            // Senha nova invalida as sessões abertas em outros dispositivos.
            await _refreshTokens.RevokeAllAsync(user.Id);
            _logger.LogInformation("Password changed for user: {UserId}", userId);
            return OperationResult.SuccessResult();
        }

        var error = result.Errors.FirstOrDefault();
        var errorMessage = IdentityErrorTranslator.Describe(error, _userManager.Options?.Password.RequiredLength ?? 8, "A nova senha");

        _logger.LogError("Failed to change password for user {UserId}: {Errors}", 
            userId, string.Join(", ", result.Errors.Select(e => e.Description)));
        
        return OperationResult.FailureResult(errorMessage, error?.Code ?? "CHANGE_PASSWORD_FAILED");
    }

    public async Task<bool> UpdatePhotoAsync(string userId, string photoUrl)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
        {
            _logger.LogWarning("User not found: {UserId}", userId);
            return false;
        }

        user.PhotoUrl = photoUrl;
        var result = await _userManager.UpdateAsync(user);
        
        if (result.Succeeded)
        {
            _logger.LogInformation("Photo updated for user: {UserId}", userId);
            return true;
        }

        _logger.LogError("Failed to update photo for user {UserId}: {Errors}", 
            userId, string.Join(", ", result.Errors.Select(e => e.Description)));
        return false;
    }
}
