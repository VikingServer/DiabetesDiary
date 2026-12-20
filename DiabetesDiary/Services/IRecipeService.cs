using DiabetesDiary.Dtos.Recipes;

namespace DiabetesDiary.Services;

public interface IRecipeService
{
    Task<RecipeResponse> CreateAsync(Guid userId, CreateRecipeRequest request, CancellationToken cancellationToken = default);

    Task<RecipeListResponse> GetAllAsync(Guid userId, bool includeArchived = false, int skip = 0, int take = 20, CancellationToken cancellationToken = default);

    Task<RecipeResponse?> GetByIdAsync(Guid id, Guid userId, CancellationToken cancellationToken = default);

    Task<bool> ArchiveAsync(Guid id, Guid userId, CancellationToken cancellationToken = default);

    Task<RecipeResponse?> UpdateAsync(Guid id, Guid userId, UpdateRecipeRequest request, CancellationToken cancellationToken = default);
}
