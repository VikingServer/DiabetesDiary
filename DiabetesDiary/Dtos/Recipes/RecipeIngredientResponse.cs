namespace DiabetesDiary.Dtos.Recipes;

public sealed record RecipeIngredientResponse(
    Guid Id,
    Guid FoodProductId,
    decimal WeightGrams,
    string ProductNameSnapshot,
    decimal CarbsPer100GramsSnapshot);