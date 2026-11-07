using DiabetesDiary.Dtos.Meals;

namespace DiabetesDiary.Services;

public interface IMealService
{
    Task<MealListResponse> GetAllAsync(Guid userId, DateTime? from = null, DateTime? to = null, int skip = 0, int take = 20, CancellationToken cancellationToken = default);

    Task<MealResponse?> GetByIdAsync(Guid id, Guid userId, CancellationToken cancellationToken = default);

    Task<MealResponse> CreateAsync(Guid userId, CreateMealRequest request, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(Guid id, Guid userId, CancellationToken cancellationToken = default);
    Task<MealResponse?> UpdateAsync(Guid id, Guid userId, UpdateMealRequest request, CancellationToken cancellationToken = default);
}