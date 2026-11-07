using DiabetesDiary.Domain.Entities;

namespace DiabetesDiary.Domain.Interfaces;

public interface IMealRepository
{
    Task<(IReadOnlyList<Meal> Items, int TotalCount)> GetByUserIdAsync(
        Guid userId,
        DateTime? from = null,
        DateTime? to = null,
        int skip = 0,
        int take = 20,
        CancellationToken cancellationToken = default);

    Task<Meal?> GetByIdForUserAsync(Guid id, Guid userId, CancellationToken cancellationToken = default);

    Task<Meal?> GetOwnedByIdAsync(Guid id, Guid userId, CancellationToken cancellationToken = default);

    Task AddAsync(Meal meal, CancellationToken cancellationToken = default);

    void Delete(Meal meal);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    void AddItem(MealItem item);
}