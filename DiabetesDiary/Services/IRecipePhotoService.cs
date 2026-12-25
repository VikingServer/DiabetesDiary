using DiabetesDiary.Domain.Entities;

namespace DiabetesDiary.Services;

public interface IRecipePhotoService
{
    Task<RecipePhoto?> GetAsync(Guid recipeId, Guid userId, CancellationToken cancellationToken);

    Task<bool> SaveAsync(Guid recipeId, Guid userId, byte[] content, CancellationToken cancellationToken);
}