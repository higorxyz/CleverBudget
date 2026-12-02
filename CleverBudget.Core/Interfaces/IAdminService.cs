using CleverBudget.Core.Common;
using CleverBudget.Core.DTOs;

namespace CleverBudget.Core.Interfaces;

public interface IAdminService
{
    /// <summary>Estatísticas de usuários, dados e armazenamento (sem a parte de runtime, preenchida pela API).</summary>
    Task<AdminOverviewDto> GetOverviewAsync(CancellationToken cancellationToken = default);

    Task<PagedResult<AdminUserDto>> GetUsersAsync(int page, int pageSize, string? search, CancellationToken cancellationToken = default);

    Task<OperationResult> UnlockUserAsync(string userId);

    Task<OperationResult> RevokeSessionsAsync(string userId);
}
