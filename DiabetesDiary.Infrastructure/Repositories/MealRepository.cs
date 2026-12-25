using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Interfaces;
using DiabetesDiary.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DiabetesDiary.Infrastructure.Repositories;

public class MealRepository : IMealRepository
{
    private readonly ApplicationDbContext _context;

    public MealRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<(IReadOnlyList<Meal> Items, int TotalCount)> GetByUserIdAsync(Guid userId, DateTime? from = null, DateTime? to = null, int skip = 0, int take = 20, CancellationToken cancellationToken = default)
    {
        if (skip < 0)
            throw new ArgumentOutOfRangeException(nameof(skip));

        if (take < 1 || take > 100)
            throw new ArgumentOutOfRangeException(nameof(take));

        if (from.HasValue && to.HasValue && from.Value > to.Value)
            throw new ArgumentException("Начало периода не должно быть позже конца.", nameof(from));

        var query = _context.Meals.AsNoTracking().Where(m => m.UserId == userId);

        if (from.HasValue)
            query = query.Where(m => m.DateTime >= from.Value);

        if (to.HasValue)
            query = query.Where(m => m.DateTime <= to.Value);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query.OrderByDescending(meal => meal.DateTime)
                               .ThenBy(meal => meal.Id)
                               .Skip(skip)
                               .Take(take)
                               .Include(meal => meal.Items)
                               .ThenInclude(item => item.RecipeIngredients)
                               .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<Meal?> GetByIdForUserAsync(Guid id, Guid userId, CancellationToken cancellationToken = default)
    {
        return await _context.Meals.AsNoTracking().Include(meal => meal.Items).ThenInclude(item => item.RecipeIngredients)
                                   .SingleOrDefaultAsync(meal => meal.Id == id && meal.UserId == userId, cancellationToken);
    }

    public async Task<Meal?> GetOwnedByIdAsync(Guid id, Guid userId, CancellationToken cancellationToken = default)
    {
        return await _context.Meals.Include(meal => meal.Items).ThenInclude(item => item.RecipeIngredients)
                                   .SingleOrDefaultAsync(meal => meal.Id == id && meal.UserId == userId, cancellationToken);
    }

    public async Task AddAsync(Meal meal, CancellationToken cancellationToken = default)
    {
        await _context.Meals.AddAsync(meal, cancellationToken);
    }

    public void Delete(Meal meal)
    {
        _context.Meals.Remove(meal);
    }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return await _context.SaveChangesAsync(cancellationToken);
    }

    public void AddItem(MealItem item)
    {
        _context.MealItems.Add(item);
    }
}