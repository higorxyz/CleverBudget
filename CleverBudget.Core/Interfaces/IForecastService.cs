using CleverBudget.Core.DTOs;

namespace CleverBudget.Core.Interfaces;

public interface IForecastService
{
    /// <summary>Previsão do mês atual e dos seguintes (<paramref name="months"/> meses no total, máximo 12).</summary>
    Task<ForecastDto> GetForecastAsync(string userId, int months = 3, CancellationToken cancellationToken = default);
}
