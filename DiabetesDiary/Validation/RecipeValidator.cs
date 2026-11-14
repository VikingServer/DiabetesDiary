using System.ComponentModel.DataAnnotations;
using DiabetesDiary.Dtos.Recipes;

namespace DiabetesDiary.Validation;

public static class RecipeValidator
{
    public static IEnumerable<ValidationResult> Validate(CreateRecipeRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            yield return Error("Укажите название рецепта.", "name");
        else if (request.Name.Length > 200)
            yield return Error("Название рецепта не должно превышать 200 символов.", "name");

        foreach (var error in ValidateWeight(request.FinishedWeightGrams, "finishedWeightGrams"))
            yield return error;

        if (request.Ingredients is null)
        {
            yield return Error("Укажите состав рецепта.", "ingredients");
            yield break;
        }

        if (request.Ingredients.Count < 1 || request.Ingredients.Count > 200)
        {
            yield return Error("Рецепт должен содержать от 1 до 200 ингредиентов.", "ingredients");
            yield break;
        }

        for (var index = 0; index < request.Ingredients.Count; index++)
        {
            var ingredient = request.Ingredients[index];
            var prefix = $"ingredients[{index}]";

            if (ingredient is null)
            {
                yield return Error("Укажите ингредиент.", prefix);
                continue;
            }

            if (ingredient.FoodProductId == Guid.Empty)
                yield return Error("Укажите продукт.", $"{prefix}.foodProductId");

            foreach (var error in ValidateWeight(ingredient.WeightGrams, $"{prefix}.weightGrams"))
                yield return error;
        }
    }

    public static IEnumerable<ValidationResult> Validate(UpdateRecipeRequest request)
    {
        var ingredients = request.Ingredients?.Select(ingredient =>
        {
            if (ingredient is null)
                return null;

            return new CreateRecipeIngredientRequest(ingredient.FoodProductId, ingredient.WeightGrams);
        }).ToArray();

        var createRequest = new CreateRecipeRequest(request.Name, request.FinishedWeightGrams, ingredients);

        foreach (var error in Validate(createRequest))
            yield return error;

        if (request.Ingredients is null || request.Ingredients.Count < 1 || request.Ingredients.Count > 200)
            yield break;

        var seenIds = new HashSet<Guid>();

        for (var index = 0; index < request.Ingredients.Count; index++)
        {
            var ingredient = request.Ingredients[index];

            if (ingredient?.Id is not Guid id)
                continue;

            var field = $"ingredients[{index}].id";

            if (id == Guid.Empty)
                yield return Error("Id существующего ингредиента не может быть пустым.", field);
            else if (!seenIds.Add(id))
                yield return Error("Id ингредиента не должен повторяться.", field);
        }
    }

    private static IEnumerable<ValidationResult> ValidateWeight(decimal weight, string field)
    {
        if (weight <= 0m || weight > 100000m)
            yield return Error("Масса должна быть больше 0 и не превышать 100000 г.", field);
        else if (decimal.Round(weight, 2) != weight)
            yield return Error("Масса допускает не более 2 знаков после запятой.", field);
    }

    private static ValidationResult Error(string message, string field)
    {
        return new ValidationResult(message, new[] { field });
    }
}