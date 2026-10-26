using System.ComponentModel.DataAnnotations;

namespace DiabetesDiary.Validation;

public static class FoodProductValidator
{
    public static IEnumerable<ValidationResult> Validate(
        string? name,
        decimal carbsPer100Grams,
        string? source)
    {
        if (string.IsNullOrWhiteSpace(name))
            yield return new ValidationResult("Укажите название продукта.", new[] { "name" });
        else if (name.Length > 200)
            yield return new ValidationResult("Название продукта не должно превышать 200 символов.", new[] { "name" });

        if (carbsPer100Grams < 0 || carbsPer100Grams > 100)
            yield return new ValidationResult("Углеводы на 100 г должны быть от 0 до 100 включительно.", new[] { "carbsPer100Grams" });
        else if (decimal.Round(carbsPer100Grams, 4) != carbsPer100Grams)
            yield return new ValidationResult("Углеводы на 100 г допускают не более 4 знаков после запятой.", new[] { "carbsPer100Grams" });

        if (source is not null && source.Length > 500)
            yield return new ValidationResult("Источник не должен превышать 500 символов.", new[] { "source" });
    }
}