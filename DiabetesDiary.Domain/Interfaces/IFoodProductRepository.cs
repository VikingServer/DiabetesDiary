using DiabetesDiary.Domain.Entities;

namespace DiabetesDiary.Domain.Interfaces;

public interface IFoodProductRepository
{
    Task<(IReadOnlyList<FoodProduct> Items, int TotalCount)> GetAvailableAsync(
        Guid userId,
        string? search = null,
        bool includeArchived = false,
        int skip = 0,
        int take = 20,
        CancellationToken cancellationToken = default);

    Task<FoodProduct?> GetAvailableByIdAsync(Guid id, Guid userId, CancellationToken cancellationToken = default);

    Task<FoodProduct?> GetOwnedByIdAsync(Guid id, Guid userId, CancellationToken cancellationToken = default);

    Task AddAsync(FoodProduct product, CancellationToken cancellationToken = default);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}