using DiabetesDiary.Domain.Entities;

namespace DiabetesDiary.Domain.Interfaces;

public interface IRecipePhotoRepository
{
    Task<RecipePhoto?> GetAsync(Guid recipeId, Guid userId, CancellationToken cancellationToken);

    Task<bool> SaveAsync(RecipePhoto photo, Guid userId, CancellationToken cancellationToken);
}