using System.ComponentModel.DataAnnotations;
using DiabetesDiary.Domain.Enums;
using DiabetesDiary.Dtos.Meals;

namespace DiabetesDiary.Validation;

public static class MealValidator
{
    public static IEnumerable<ValidationResult> Validate(UpdateMealRequest request)
    {
        var items = request.Items;

        var mealErrors = ValidateMeal(request.DateTime, request.MealType, request.Description, items);

        if (items is null || !HasValidItemCount(items.Count))
            return mealErrors;

        var itemErrors = ValidateUpdateItems(items);

        return mealErrors.Concat(itemErrors);
    }

    public static IEnumerable<ValidationResult> Validate(CreateMealRequest request)
    {
        var items = request.Items;

        var mealErrors = ValidateMeal(
            request.DateTime, request.MealType, request.Description, items);

        if (items is null || !HasValidItemCount(items.Count))
            return mealErrors;

        var itemErrors = ValidateCreateItems(items);

        return mealErrors.Concat(itemErrors);
    }

    private static IEnumerable<ValidationResult> ValidateCreateItems(IReadOnlyList<CreateMealItemRequest?> items)
    {
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            var prefix = $"items[{index}]";

            if (item is null)
            {
                yield return MissingMealItemError(prefix);
                continue;
            }

            foreach (var error in ValidateCreateItem(item, prefix))
            {
                yield return error;
            }
        }
    }

    private static IEnumerable<ValidationResult> ValidateMeal<TItem>(DateTime dateTime, MealType mealType, string? description, IReadOnlyList<TItem?>? items)
    {
        if (dateTime == default || dateTime.Kind != DateTimeKind.Utc)
            yield return Error("Укажите дату и время приёма пищи с часовым поясом.", "dateTime");

        if (!Enum.IsDefined(mealType))
            yield return Error("Указан недопустимый тип приёма пищи.", "mealType");

        if (description is { Length: > 500 })
            yield return Error("Описание не должно превышать 500 символов.", "description");

        if (items is null || !HasValidItemCount(items.Count))
            yield return Error("Приём пищи должен содержать от 1 до 100 строк.", "items");
    }

    private static IEnumerable<ValidationResult> ValidateUpdateItems(IReadOnlyList<UpdateMealItemRequest?> items)
    {
        var seenIds = new HashSet<Guid>();

        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            var prefix = $"items[{index}]";

            if (item is null)
            {
                yield return MissingMealItemError(prefix);
                continue;
            }

            foreach (var error in ValidateUpdateItem(item, prefix, seenIds))
            {
                yield return error;
            }
        }
    }

    private static bool HasValidItemCount(int count) => count is >= 1 and <= 100;

    private static IEnumerable<ValidationResult> ValidateCreateItem(CreateMealItemRequest item, string prefix)
    {
        return item switch
        {
            CreateProductMealItemRequest product => ValidateProduct(product.FoodProductId, product.WeightGrams, prefix),
            CreateManualCarbsMealItemRequest manual => ValidateManualCarbs(manual.Name, manual.CarbsGrams, prefix),
            CreateRecipePortionMealItemRequest portion => ValidateRecipePortion(portion.RecipeId, portion.WeightGrams, portion.FinishedWeightGrams,
                                                                portion.HasFinishedWeightGrams, prefix),
            _ => new[] { InvalidKind(prefix) }
        };
    }

    private static IEnumerable<ValidationResult> ValidateUpdateItem(UpdateMealItemRequest item, string prefix, HashSet<Guid> seenIds)
    {
        if (item.Id is Guid id)
        {
            if (id == Guid.Empty)
                yield return Error("Укажите непустой идентификатор строки.", $"{prefix}.id");
            else if (!seenIds.Add(id))
                yield return Error("Идентификатор строки уже указан в запросе.", $"{prefix}.id");
        }

        var errors = item switch
        {
            UpdateProductMealItemRequest product => ValidateProduct(product.FoodProductId, product.WeightGrams, prefix),
            UpdateManualCarbsMealItemRequest manual => ValidateManualCarbs(manual.Name, manual.CarbsGrams, prefix),
            UpdateRecipePortionMealItemRequest portion => ValidateRecipePortion(portion.RecipeId, portion.WeightGrams, portion.FinishedWeightGrams,
                                                                        portion.HasFinishedWeightGrams, prefix),
            _ => new[] { InvalidKind(prefix) }
        };

        foreach (var error in errors)
            yield return error;
    }

    private static IEnumerable<ValidationResult> ValidateProduct(Guid foodProductId, decimal weightGrams, string prefix)
    {
        if (foodProductId == Guid.Empty)
            yield return Error("Укажите продукт.", $"{prefix}.foodProductId");

        if (weightGrams < 0.01m || weightGrams > 5000m)
            yield return Error("Вес должен быть от 0,01 до 5000 г.", $"{prefix}.weightGrams");
        else if (!HasValidPrecision(weightGrams))
            yield return Error("Вес допускает не более двух знаков после запятой.", $"{prefix}.weightGrams");
    }

    private static IEnumerable<ValidationResult> ValidateManualCarbs(string? name, decimal carbsGrams, string prefix)
    {
        if (string.IsNullOrWhiteSpace(name))
            yield return Error("Укажите название строки ввода.", $"{prefix}.name");
        else if (name.Length > 200)
            yield return Error("Название не должно превышать 200 символов.", $"{prefix}.name");

        if (carbsGrams < 0m || carbsGrams > 1000m)
            yield return Error("Углеводы должны быть от 0 до 1000 г.", $"{prefix}.carbsGrams");
        else if (!HasValidPrecision(carbsGrams))
            yield return Error("Углеводы допускают не более двух знаков после запятой.", $"{prefix}.carbsGrams");
    }

    private static ValidationResult MissingMealItemError(string prefix)
    {
        return Error("Укажите строку приёма пищи.", prefix);
    }

    private static IEnumerable<ValidationResult> ValidateRecipePortion(
        Guid recipeId,
        decimal weightGrams,
        decimal? finishedWeightGrams,
        bool hasFinishedWeightGrams,
        string prefix)
    {
        if (recipeId == Guid.Empty)
            yield return Error("Укажите рецепт.", $"{prefix}.recipeId");

        if (weightGrams < 0.01m || weightGrams > 5000m)
            yield return Error("Вес порции должен быть от 0,01 до 5000 г.", $"{prefix}.weightGrams");
        else if (!HasValidPrecision(weightGrams))
            yield return Error("Вес допускает не более двух знаков после запятой.", $"{prefix}.weightGrams");

        if (!hasFinishedWeightGrams)
            yield break;

        var field = $"{prefix}.finishedWeightGrams";

        if (finishedWeightGrams is not decimal finishedWeight)
        {
            yield return Error("Конечный вес блюда не может быть null.", field);
            yield break;
        }

        if (finishedWeight < 0.01m || finishedWeight > 100000m)
            yield return Error("Конечный вес блюда должен быть от 0,01 до 100000 г.", field);
        else if (!HasValidPrecision(finishedWeight))
            yield return Error("Конечный вес блюда допускает не более двух знаков после запятой.", field);
        else if (weightGrams > finishedWeight)
            yield return Error("Вес порции не должен превышать конечный вес блюда.", $"{prefix}.weightGrams");
    }

    private static bool HasValidPrecision(decimal value) => decimal.Round(value, 2) == value;

    private static ValidationResult InvalidKind(string prefix) => Error("Укажите тип: Product, ManualCarbs или RecipePortion.", $"{prefix}.kind");

    private static ValidationResult Error(string message, string field) => new(message, new[] { field });
}