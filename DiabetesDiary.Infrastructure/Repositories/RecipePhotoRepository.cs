using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Interfaces;
using DiabetesDiary.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DiabetesDiary.Infrastructure.Repositories;

public sealed class RecipePhotoRepository(ApplicationDbContext context) : IRecipePhotoRepository
{
    public Task<RecipePhoto?> GetAsync(Guid recipeId, Guid userId, CancellationToken cancellationToken)
    {
        return context.RecipePhotos.AsNoTracking().Where(photo => photo.RecipeId == recipeId)
                                   .Where(photo => context.Recipes.Any(recipe => recipe.Id == photo.RecipeId
                                          && recipe.UserId == userId))
                                   .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<bool> SaveAsync(RecipePhoto photo, Guid userId, CancellationToken cancellationToken)
    {
        var affectedRows = await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "RecipePhotos" ("RecipeId", "Content", "ContentType", "UpdatedAt")
            SELECT "Id", {photo.Content}, {photo.ContentType}, {photo.UpdatedAt}
            FROM "Recipes"
            WHERE "Id" = {photo.RecipeId} AND "UserId" = {userId}
            ON CONFLICT ("RecipeId") DO UPDATE SET
                "Content" = EXCLUDED."Content",
                "ContentType" = EXCLUDED."ContentType",
                "UpdatedAt" = EXCLUDED."UpdatedAt"
            """,
            cancellationToken);

        return affectedRows == 1;
    }
}