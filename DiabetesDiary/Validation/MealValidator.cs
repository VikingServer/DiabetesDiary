using System.ComponentModel.DataAnnotations;
using DiabetesDiary.Dtos.Meals;

namespace DiabetesDiary.Validation;

public static class MealValidator
{
    public static IEnumerable<ValidationResult> Validate(CreateMealRequest request)
    {
        if (request.DateTime == default || request.DateTime.Kind != DateTimeKind.Utc)
            yield return Error("Укажите дату и время приёма пищи с часовым поясом.", "dateTime");

        if (!Enum.IsDefined(request.MealType))
            yield return Error("Указан недопустимый тип приёма пищи.", "mealType");

        if (request.Description is { Length: > 500 })
            yield return Error("Описание не должно превышать 500 символов.", "description");

        if (request.Items is null || request.Items.Count < 1 || request.Items.Count > 100)
        {
            yield return Error("Приём пищи должен содержать от 1 до 100 строк.", "items");

            yield break;
        }

        for (var index = 0; index < request.Items.Count; index++)
        {
            var prefix = $"items[{index}]";

            switch (request.Items[index])
            {
                case null:
                    yield return Error("Укажите строку приёма пищи.", prefix);
                    break;

                case CreateProductMealItemRequest product:
                    if (product.FoodProductId == Guid.Empty)
                        yield return Error("Укажите продукт.", $"{prefix}.foodProductId");

                    if (product.WeightGrams < 0.01m || product.WeightGrams > 5000m)
                        yield return Error("Вес должен быть от 0,01 до 5000 г.", $"{prefix}.weightGrams");
                    else if (!HasValidPrecision(product.WeightGrams))
                        yield return Error("Вес допускает не более двух знаков после запятой.", $"{prefix}.weightGrams");

                    break;

                case CreateManualCarbsMealItemRequest manual:
                    if (string.IsNullOrWhiteSpace(manual.Name))
                        yield return Error("Укажите название ручной строки.", $"{prefix}.name");
                    else if (manual.Name.Length > 200)
                        yield return Error("Название не должно превышать 200 символов.", $"{prefix}.name");

                    if (manual.CarbsGrams < 0m || manual.CarbsGrams > 1000m)
                        yield return Error("Углеводы должны быть от 0 до 1000 г.", $"{prefix}.carbsGrams");
                    else if (!HasValidPrecision(manual.CarbsGrams))
                        yield return Error("Углеводы допускают не более двух знаков после запятой.", $"{prefix}.carbsGrams");

                    break;

                default:
                    yield return Error("Укажите kind: Product или ManualCarbs.", $"{prefix}.kind");
                    break;
            }
        }
    }

    private static bool HasValidPrecision(decimal value) => decimal.Round(value, 2) == value;

    private static ValidationResult Error(string message, string field) => new(message, new[] { field });
}