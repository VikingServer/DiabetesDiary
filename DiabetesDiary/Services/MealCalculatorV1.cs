using System.ComponentModel.DataAnnotations;

namespace DiabetesDiary.Services;

public static class MealCalculatorV1
{
    public const int Version = 1;

    public static decimal CalculateProductCarbs(decimal weightGrams, decimal carbsPer100Grams)
    {
        ValidateNumber(weightGrams, 0.01m, 5000m, "weightGrams", "Вес должен быть от 0,01 до 5000 г.");

        ValidateNumber(carbsPer100Grams, 0m, 100m, "carbsPer100Grams", "Углеводы на 100 г должны быть от 0 до 100.");

        var carbs = weightGrams * carbsPer100Grams / 100m;

        if (carbs > 1000m)
        {
            throw Error("Углеводы строки не должны превышать 1000 г.", "carbsGrams");
        }

        return decimal.Round(carbs, 2, MidpointRounding.AwayFromZero);
    }

    public static decimal ValidateManualCarbs(decimal carbsGrams)
    {
        ValidateNumber(carbsGrams, 0m, 1000m, "carbsGrams", "Углеводы должны быть от 0 до 1000 г.");

        return carbsGrams;
    }

    public static decimal CalculateMealCarbs(IReadOnlyCollection<decimal> itemCarbs)
    {
        ArgumentNullException.ThrowIfNull(itemCarbs);

        if (itemCarbs.Count < 1 || itemCarbs.Count > 100)
            throw Error("Приём пищи должен содержать от 1 до 100 строк.", "items");

        decimal total = 0m;

        foreach (var carbs in itemCarbs)
        {
            ValidateNumber(carbs, 0m, 1000m, "items", "Углеводы каждой строки должны быть от 0 до 1000 г.");

            total += carbs;
        }

        if (total > 1000m)
            throw Error("Углеводы приёма пищи не должны превышать 1000 г.", "items");

        return total;
    }

    public static decimal CalculateBreadUnits(decimal carbsGrams, decimal carbsGramsPerBreadUnit)
    {
        ValidateNumber(carbsGrams, 0m, 1000m, "carbsGrams", "Углеводы должны быть от 0 до 1000 г.");

        ValidateNumber(carbsGramsPerBreadUnit, 12m, 12m, "carbsGramsPerBreadUnit", "Коэффициент первой версии должен быть равен 12.");

        return decimal.Round(carbsGrams / carbsGramsPerBreadUnit, 2, MidpointRounding.AwayFromZero);
    }

    public static decimal CalculateRecipePortionCarbs(IReadOnlyCollection<(decimal WeightGrams, decimal CarbsPer100Grams)> ingredients,
                                                       decimal weightGrams,
                                                       decimal finishedWeightGrams)
    {
        ArgumentNullException.ThrowIfNull(ingredients);

        ValidateNumber(weightGrams, 0.01m, 5000m, "weightGrams", "Вес порции должен быть от 0,01 до 5000 г.");

        ValidateNumber(finishedWeightGrams, 0.01m, 100000m, "finishedWeightGrams", "Выход блюда должен быть от 0,01 до 100000 г.");

        if (weightGrams > finishedWeightGrams)
            throw Error("Вес порции не должен превышать выход блюда.", "weightGrams");

        if (ingredients.Count < 1 || ingredients.Count > 200)
            throw Error("Рецепт должен содержать от 1 до 200 ингредиентов.", "ingredients");

        decimal totalCarbs = 0m;
        var index = 0;

        foreach (var ingredient in ingredients)
        {
            var prefix = $"ingredients[{index}]";

            ValidateNumber(
                ingredient.WeightGrams, 0.01m, 100000m,
                $"{prefix}.weightGrams", "Вес ингредиента должен быть от 0,01 до 100000 г.");

            ValidateNumber(
                ingredient.CarbsPer100Grams, 0m, 100m,
                $"{prefix}.carbsPer100Grams", "Углеводы на 100 г должны быть от 0 до 100.");

            var ingredientCarbs = ingredient.WeightGrams * ingredient.CarbsPer100Grams / 100m;
            totalCarbs += ingredientCarbs;

            index++;
        }

        var portionCarbs = totalCarbs * weightGrams / finishedWeightGrams;

        if (portionCarbs > 1000m)
            throw Error("Углеводы порции не должны превышать 1000 г.", "carbsGrams");

        return decimal.Round(portionCarbs, 2, MidpointRounding.AwayFromZero);
    }

    private static void ValidateNumber(decimal value, decimal min, decimal max, string field, string rangeMessage)
    {
        if (value < min || value > max)
            throw Error(rangeMessage, field);

        if (decimal.Round(value, 2) != value)
            throw Error("Допускается не более двух знаков после запятой.", field);
    }

    private static ValidationException Error(string message, string field)
    {
        return new ValidationException(new ValidationResult(message, new[] { field }), validatingAttribute: null, value: null);
    }
}