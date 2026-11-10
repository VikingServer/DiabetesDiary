using System.ComponentModel.DataAnnotations;
using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Enums;
using DiabetesDiary.Domain.Interfaces;
using DiabetesDiary.Dtos.Meals;
using DiabetesDiary.Serialization;
using DiabetesDiary.Validation;

namespace DiabetesDiary.Services;

public class MealService : IMealService
{
    private readonly IMealRepository _mealRepository;
    private readonly IFoodProductRepository _foodProductRepository;

    private sealed record MealItemChange(MealItem Item, string NameSnapshot, decimal? WeightGrams, decimal CarbsGrams);

    private sealed record MealCompositionChange(IReadOnlyList<MealItemChange> UpdatedItems, IReadOnlyList<MealItem> AddedItems,
                                                IReadOnlyList<MealItem> RemovedItems, decimal TotalCarbsGrams);

    public MealService(IMealRepository mealRepository, IFoodProductRepository foodProductRepository)
    {
        _mealRepository = mealRepository;
        _foodProductRepository = foodProductRepository;
    }

    public async Task<MealResponse> CreateAsync(Guid userId, CreateMealRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var error = MealValidator.Validate(request).FirstOrDefault();

        if (error is not null)
            throw new ValidationException(error, validatingAttribute: null, value: null);

        var meal = new Meal
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            DateTime = UtcMinuteDateTimeConverter.Truncate(request.DateTime),
            MealType = request.MealType,
            Description = request.Description?.Trim(),
            CarbsGramsPerBreadUnit = 12m
        };

        var snapshotCreatedAt = UtcMinuteDateTimeConverter.Truncate(DateTime.UtcNow);

        var items = request.Items!;

        for (var index = 0; index < items.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var item = await BuildNewItemAsync(meal, items[index]!, $"items[{index}]", snapshotCreatedAt, cancellationToken);

            meal.Items.Add(item);
        }

        meal.CarbsGrams = MealCalculatorV1.CalculateMealCarbs(meal.Items.Select(item => item.CarbsGrams).ToArray());

        var response = ToResponse(meal);

        await _mealRepository.AddAsync(meal, cancellationToken);
        await _mealRepository.SaveChangesAsync(cancellationToken);

        return response;
    }

    public async Task<MealListResponse> GetAllAsync(Guid userId, DateTime? from = null, DateTime? to = null, int skip = 0, int take = 20,
                                                    CancellationToken cancellationToken = default)
    {
        if (skip < 0)
        {
            throw Error(
                "Количество пропускаемых записей не может быть отрицательным.",
                "skip");
        }

        if (take < 1 || take > 100)
        {
            throw Error(
                "Размер страницы должен быть от 1 до 100.",
                "take");
        }

        if (from.HasValue)
        {
            ValidateFilterDate(from.Value, "from");
            from = UtcMinuteDateTimeConverter.Truncate(from.Value);
        }

        if (to.HasValue)
        {
            ValidateFilterDate(to.Value, "to");
            to = UtcMinuteDateTimeConverter.Truncate(to.Value);
        }

        if (from.HasValue && to.HasValue && from.Value > to.Value)
        {
            throw Error(
                "Начало периода не может быть позже окончания.",
                "from");
        }

        var result = await _mealRepository.GetByUserIdAsync(
            userId,
            from,
            to,
            skip,
            take,
            cancellationToken);

        var items = result.Items.Select(ToResponse).ToArray();

        return new MealListResponse(
            items,
            result.TotalCount,
            skip,
            take);
    }

    public async Task<MealResponse?> GetByIdAsync(Guid id, Guid userId, CancellationToken cancellationToken = default)
    {
        var meal = await _mealRepository.GetByIdForUserAsync(id, userId, cancellationToken);

        return meal is null ? null : ToResponse(meal);
    }

    public async Task<bool> DeleteAsync(Guid id, Guid userId, CancellationToken cancellationToken = default)
    {
        var meal = await _mealRepository.GetOwnedByIdAsync(id, userId, cancellationToken);

        if (meal is null)
            return false;

        _mealRepository.Delete(meal);
        await _mealRepository.SaveChangesAsync(cancellationToken);

        return true;
    }

    public async Task<MealResponse?> UpdateAsync(Guid id, Guid userId, UpdateMealRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var error = MealValidator.Validate(request).FirstOrDefault();

        if (error is not null)
            throw new ValidationException(
                error, validatingAttribute: null, value: null);

        var meal = await _mealRepository.GetOwnedByIdAsync(
            id, userId, cancellationToken);

        if (meal is null)
            return null;

        var composition = await PrepareCompositionAsync(
            meal, request.Items!, cancellationToken);

        ApplyMealUpdate(meal, request, composition);

        var response = ToResponse(meal);

        await _mealRepository.SaveChangesAsync(cancellationToken);

        return response;
    }

    private async Task<MealCompositionChange> PrepareCompositionAsync(Meal meal, IReadOnlyList<UpdateMealItemRequest?> items, CancellationToken cancellationToken)
    {
        var remainingItems = meal.Items.ToDictionary(item => item.Id);
        var updatedItems = new List<MealItemChange>();
        var addedItems = new List<MealItem>();

        var snapshotCreatedAt = UtcMinuteDateTimeConverter.Truncate(DateTime.UtcNow);

        for (var index = 0; index < items.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var requestedItem = items[index]!;
            var prefix = $"items[{index}]";

            if (requestedItem.Id is not Guid itemId)
            {
                var createRequest = ToCreateItemRequest(requestedItem, prefix);

                var newItem = await BuildNewItemAsync(meal, createRequest, prefix, snapshotCreatedAt, cancellationToken);

                addedItems.Add(newItem);
                continue;
            }

            if (!remainingItems.Remove(itemId, out var existingItem))
            {
                throw Error("Строка не найдена в этом приёме пищи.", $"{prefix}.id");
            }

            var change = PrepareItemChange(existingItem, requestedItem, prefix);

            updatedItems.Add(change);
        }

        var itemCarbs = updatedItems.Select(change => change.CarbsGrams).Concat(addedItems.Select(item => item.CarbsGrams)).ToArray();

        var totalCarbs = MealCalculatorV1.CalculateMealCarbs(itemCarbs);

        return new MealCompositionChange(updatedItems, addedItems, remainingItems.Values.ToArray(), totalCarbs);
    }

    private void ApplyMealUpdate(Meal meal, UpdateMealRequest request, MealCompositionChange composition)
    {
        meal.DateTime = UtcMinuteDateTimeConverter.Truncate(request.DateTime);
        meal.MealType = request.MealType;
        meal.Description = request.Description?.Trim();
        meal.CarbsGrams = composition.TotalCarbsGrams;

        foreach (var change in composition.UpdatedItems)
        {
            change.Item.NameSnapshot = change.NameSnapshot;
            change.Item.WeightGrams = change.WeightGrams;
            change.Item.CarbsGrams = change.CarbsGrams;
        }

        foreach (var removedItem in composition.RemovedItems)
            meal.Items.Remove(removedItem);

        foreach (var addedItem in composition.AddedItems)
        {
            meal.Items.Add(addedItem);
            _mealRepository.AddItem(addedItem);
        }
    }

    private static CreateMealItemRequest ToCreateItemRequest(UpdateMealItemRequest item, string prefix)
    {
        return item switch
        {
            UpdateProductMealItemRequest product => new CreateProductMealItemRequest(product.FoodProductId, product.WeightGrams),
            UpdateManualCarbsMealItemRequest manual => new CreateManualCarbsMealItemRequest(manual.Name, manual.CarbsGrams),
            _ => throw Error("Укажите kind: Product или ManualCarbs.", $"{prefix}.kind")
        };
    }

    private static MealItemChange PrepareItemChange(MealItem item, UpdateMealItemRequest request, string prefix)
    {
        if (request is UpdateProductMealItemRequest product && item.Kind == MealItemKind.Product)
        {
            if (item.FoodProductId != product.FoodProductId)
                throw Error("Нельзя изменить продукт существующей строки.", $"{prefix}.foodProductId");

            var carbs = CalculateUpdatedProductCarbs(item, product.WeightGrams, prefix);

            return new MealItemChange(item, item.NameSnapshot, product.WeightGrams, carbs);
        }

        if (request is UpdateManualCarbsMealItemRequest manual && item.Kind == MealItemKind.ManualCarbs)
            return new MealItemChange(item, manual.Name.Trim(), null, manual.CarbsGrams);

        throw Error("Нельзя изменить тип существующей строки.", $"{prefix}.kind");
    }

    private static decimal CalculateUpdatedProductCarbs(MealItem item, decimal weightGrams, string prefix)
    {
        if (item.WeightGrams == weightGrams)
            return item.CarbsGrams;

        if (item.CalculationVersion != MealCalculatorV1.Version || item.CarbsPer100GramsSnapshot is not decimal savedCarbsPer100Grams)
            throw Error("Не удалось пересчитать сохранённую строку.", $"{prefix}.weightGrams");

        try
        {
            return MealCalculatorV1.CalculateProductCarbs(weightGrams, savedCarbsPer100Grams);
        }
        catch (ValidationException exception)
        {
            throw WithItemPrefix(exception, prefix);
        }
    }

    private async Task<MealItem> BuildNewItemAsync(Meal meal, CreateMealItemRequest request, string prefix, DateTime snapshotCreatedAt,
                                                   CancellationToken cancellationToken)
    {
        try
        {
            switch (request)
            {
                case CreateProductMealItemRequest productRequest:
                    return await BuildProductItemAsync(
                        meal, productRequest, snapshotCreatedAt, cancellationToken);

                case CreateManualCarbsMealItemRequest manualRequest:
                    return BuildManualItem(meal.Id, manualRequest);

                default:
                    throw Error("Укажите kind: Product или ManualCarbs.", "kind");
            }
        }
        catch (ValidationException exception)
        {
            throw WithItemPrefix(exception, prefix);
        }
    }

    private async Task<MealItem> BuildProductItemAsync(Meal meal, CreateProductMealItemRequest request, DateTime snapshotCreatedAt,
                                                       CancellationToken cancellationToken)
    {
        var product = await _foodProductRepository.GetAvailableByIdAsync(request.FoodProductId, meal.UserId, cancellationToken);

        if (product is null || product.IsArchived)
            throw Error("Продукт недоступен для добавления.", "foodProductId");

        var carbs = MealCalculatorV1.CalculateProductCarbs(request.WeightGrams, product.CarbsPer100Grams);

        return new MealItem
        {
            Id = Guid.NewGuid(),
            MealId = meal.Id,
            Kind = MealItemKind.Product,
            FoodProductId = product.Id,
            NameSnapshot = product.Name,
            SnapshotCreatedAt = snapshotCreatedAt,
            WeightGrams = request.WeightGrams,
            CarbsPer100GramsSnapshot = product.CarbsPer100Grams,
            CarbsGrams = carbs,
            CalculationVersion = MealCalculatorV1.Version
        };
    }

    private static MealItem BuildManualItem(Guid mealId, CreateManualCarbsMealItemRequest request)
    {
        var carbs = MealCalculatorV1.ValidateManualCarbs(request.CarbsGrams);

        return new MealItem
        {
            Id = Guid.NewGuid(),
            MealId = mealId,
            Kind = MealItemKind.ManualCarbs,
            NameSnapshot = request.Name.Trim(),
            CarbsGrams = carbs,
            CalculationVersion = MealCalculatorV1.Version
        };
    }

    private static void ValidateFilterDate(DateTime value, string field)
    {
        if (value == default || value.Kind != DateTimeKind.Utc)
            throw Error("Укажите дату и время в UTC.", field);
    }

    private static MealResponse ToResponse(Meal meal)
    {
        var items = meal.Items
            .Select(item => new MealItemResponse(
                item.Id,
                item.Kind,
                item.FoodProductId,
                item.NameSnapshot,
                item.SnapshotCreatedAt,
                item.WeightGrams,
                item.CarbsPer100GramsSnapshot,
                item.CarbsGrams,
                item.CalculationVersion))
            .ToArray();

        var breadUnits = MealCalculatorV1.CalculateBreadUnits(meal.CarbsGrams, meal.CarbsGramsPerBreadUnit);

        return new MealResponse(
            meal.Id,
            meal.DateTime,
            meal.MealType,
            meal.Description,
            meal.CarbsGrams,
            meal.CarbsGramsPerBreadUnit,
            breadUnits,
            items);
    }

    private static ValidationException WithItemPrefix(ValidationException exception, string prefix)
    {
        var fields = exception.ValidationResult.MemberNames.Select(field => $"{prefix}.{field}").DefaultIfEmpty(prefix).ToArray();

        return new ValidationException(new ValidationResult(exception.ValidationResult.ErrorMessage ?? exception.Message, fields),
                                       validatingAttribute: null, value: null);
    }

    private static ValidationException Error(string message, string field)
    {
        return new ValidationException(new ValidationResult(message, new[] { field }), validatingAttribute: null, value: null);
    }
}