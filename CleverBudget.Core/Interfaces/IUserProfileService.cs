using CleverBudget.Core.DTOs;

namespace CleverBudget.Core.Interfaces;

public interface IUserProfileService
{
    Task<UserProfileDto?> GetProfileAsync(string userId);
    Task<bool> UpdateProfileAsync(string userId, UpdateProfileDto dto);
    Task<OperationResult> ChangePasswordAsync(string userId, ChangePasswordDto dto);
    Task<bool> UpdatePhotoAsync(string userId, string photoUrl);

    /// <summary>Exclui a conta e todos os dados do usuário. Exige a senha atual.</summary>
    Task<OperationResult> DeleteAccountAsync(string userId, string password);

    /// <summary>Troca a moeda principal (só com a conta vazia).</summary>
    Task<OperationResult> ChangeBaseCurrencyAsync(string userId, string currency);
}
