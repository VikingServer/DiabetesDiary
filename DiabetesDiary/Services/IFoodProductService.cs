using DiabetesDiary.Dtos.FoodProducts;

namespace DiabetesDiary.Services;

public interface IFoodProductService
{
    Task<FoodProductListResponse> GetAllAsync(
        Guid userId,
        string? search = null,
        bool includeArchived = false,
        int skip = 0,
        int take = 20,
        CancellationToken cancellationToken = default);

    Task<FoodProductResponse?> GetByIdAsync( Guid id, Guid userId, CancellationToken cancellationToken = default);

    Task<FoodProductResponse> CreateAsync(Guid userId, CreateFoodProductRequest request, CancellationToken cancellationToken = default);

    Task<FoodProductResponse?> UpdateAsync(Guid id, Guid userId, UpdateFoodProductRequest request, CancellationToken cancellationToken = default);

    Task<bool> ArchiveAsync(Guid id, Guid userId, CancellationToken cancellationToken = default);
}