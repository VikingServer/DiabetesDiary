using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Interfaces;
using DiabetesDiary.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DiabetesDiary.Infrastructure.Repositories;

public class RecipeRepository : IRecipeRepository
{
    private readonly ApplicationDbContext _context;

    public RecipeRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<(IReadOnlyList<Recipe> Items, int TotalCount)> GetByUserIdAsync(Guid userId, bool includeArchived = false,
                                                            int skip = 0, int take = 20, CancellationToken cancellationToken = default)
    {
        if (skip < 0)
            throw new ArgumentOutOfRangeException(nameof(skip));

        if (take < 1 || take > 100)
            throw new ArgumentOutOfRangeException(nameof(take));

        var query = _context.Recipes.AsNoTracking().Where(recipe => recipe.UserId == userId);

        if (!includeArchived)
            query = query.Where(recipe => !recipe.IsArchived);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(recipe => recipe.Name)
            .ThenBy(recipe => recipe.Id)
            .Skip(skip)
            .Take(take)
            .Include(recipe => recipe.Ingredients)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<Recipe?> GetByIdForUserAsync(Guid id, Guid userId, CancellationToken cancellationToken = default)
    {
        return await _context.Recipes
            .AsNoTracking()
            .Include(recipe => recipe.Ingredients)
            .SingleOrDefaultAsync(recipe => recipe.Id == id && recipe.UserId == userId, cancellationToken);
    }

    public async Task<Recipe?> GetOwnedByIdAsync(Guid id, Guid userId, CancellationToken cancellationToken = default)
    {
        return await _context.Recipes
            .Include(recipe => recipe.Ingredients)
            .SingleOrDefaultAsync(recipe => recipe.Id == id && recipe.UserId == userId, cancellationToken);
    }

    public async Task AddAsync(Recipe recipe, CancellationToken cancellationToken = default)
    {
        await _context.Recipes.AddAsync(recipe, cancellationToken);
    }

    public void AddIngredient(RecipeIngredient ingredient)
    {
        _context.RecipeIngredients.Add(ingredient);
    }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return await _context.SaveChangesAsync(cancellationToken);
    }
}