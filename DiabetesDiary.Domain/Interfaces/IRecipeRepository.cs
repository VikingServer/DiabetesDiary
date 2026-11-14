using DiabetesDiary.Domain.Entities;

namespace DiabetesDiary.Domain.Interfaces;

public interface IRecipeRepository
{
    Task<(IReadOnlyList<Recipe> Items, int TotalCount)> GetByUserIdAsync(Guid userId, bool includeArchived = false,
                                                        int skip = 0, int take = 20, CancellationToken cancellationToken = default);

    Task<Recipe?> GetByIdForUserAsync(Guid id, Guid userId, CancellationToken cancellationToken = default);

    Task<Recipe?> GetOwnedByIdAsync(Guid id, Guid userId, CancellationToken cancellationToken = default);

    Task AddAsync(Recipe recipe, CancellationToken cancellationToken = default);

    void AddIngredient(RecipeIngredient ingredient);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}