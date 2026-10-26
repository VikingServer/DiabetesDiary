using System.ComponentModel.DataAnnotations;
using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Interfaces;
using DiabetesDiary.Dtos.FoodProducts;
using DiabetesDiary.Validation;

namespace DiabetesDiary.Services;

public class FoodProductService : IFoodProductService
{
    private readonly IFoodProductRepository _repository;

    public FoodProductService(IFoodProductRepository repository)
    {
        _repository = repository;
    }

    public async Task<FoodProductListResponse> GetAllAsync(
        Guid userId,
        string? search = null,
        bool includeArchived = false,
        int skip = 0,
        int take = 20,
        CancellationToken cancellationToken = default)
    {
        if (skip < 0)
        {
            throw new ValidationException(
                new ValidationResult(
                    "Количество пропускаемых записей не может быть отрицательным.",
                    new[] { "skip" }),
                validatingAttribute: null,
                value: skip);
        }

        if (take < 1 || take > 100)
        {
            throw new ValidationException(
                new ValidationResult(
                    "Размер страницы должен быть от 1 до 100.",
                    new[] { "take" }),
                validatingAttribute: null,
                value: take);
        }

        var result = await _repository.GetAvailableAsync(userId, search, includeArchived, skip, take, cancellationToken);

        var items = result.Items.Select(ToResponse).ToArray();

        return new FoodProductListResponse(items, result.TotalCount, skip, take);
    }

    public async Task<FoodProductResponse?> GetByIdAsync(Guid id, Guid userId, CancellationToken cancellationToken = default)
    {
        var product = await _repository.GetAvailableByIdAsync(id, userId, cancellationToken);

        return product is null ? null : ToResponse(product);
    }

    public async Task<FoodProductResponse> CreateAsync(Guid userId, CreateFoodProductRequest request, CancellationToken cancellationToken = default)
    {
        ValidateProduct(request.Name, request.CarbsPer100Grams, request.Source);

        var product = new FoodProduct
        {
            Id = Guid.NewGuid(),
            Name = request.Name.Trim(),
            CarbsPer100Grams = request.CarbsPer100Grams,
            OwnerId = userId,
            Source = request.Source?.Trim(),
            IsArchived = false
        };

        await _repository.AddAsync(product, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);

        return ToResponse(product);
    }

    public async Task<FoodProductResponse?> UpdateAsync(Guid id, Guid userId, UpdateFoodProductRequest request, CancellationToken cancellationToken = default)
    {
        var product = await _repository.GetOwnedByIdAsync(id, userId, cancellationToken);

        if (product is null)
            return null;

        ValidateProduct(request.Name, request.CarbsPer100Grams, request.Source);

        product.Name = request.Name.Trim();
        product.CarbsPer100Grams = request.CarbsPer100Grams;
        product.Source = request.Source?.Trim();

        await _repository.SaveChangesAsync(cancellationToken);

        return ToResponse(product);
    }

    public async Task<bool> ArchiveAsync(Guid id, Guid userId, CancellationToken cancellationToken = default)
    {
        var product = await _repository.GetOwnedByIdAsync(id, userId, cancellationToken);

        if (product is null)
            return false;

        if (!product.IsArchived)
        {
            product.IsArchived = true;
            await _repository.SaveChangesAsync(cancellationToken);
        }

        return true;
    }

    private static void ValidateProduct(string? name, decimal carbsPer100Grams, string? source)
    {
        var error = FoodProductValidator.Validate(name, carbsPer100Grams, source).FirstOrDefault();

        if (error is not null)
            throw new ValidationException(error, validatingAttribute: null, value: null);
    }

    private static FoodProductResponse ToResponse(FoodProduct product)
    {
        return new FoodProductResponse(product.Id, product.Name, product.CarbsPer100Grams, product.OwnerId, product.Source, product.IsArchived);
    }
}