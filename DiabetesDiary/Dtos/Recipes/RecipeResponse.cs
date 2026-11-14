namespace DiabetesDiary.Dtos.Recipes;

public sealed record RecipeResponse(
    Guid Id,
    string Name,
    decimal FinishedWeightGrams,
    bool IsArchived,
    IReadOnlyList<RecipeIngredientResponse> Ingredients);