using DiabetesDiary.Domain.Enums;

namespace DiabetesDiary.Dtos.Meals;

public record MealItemResponse(
    Guid Id,
    MealItemKind Kind,
    Guid? FoodProductId,
    string NameSnapshot,
    DateTime? SnapshotCreatedAt,
    decimal? WeightGrams,
    decimal? CarbsPer100GramsSnapshot,
    decimal CarbsGrams,
    int CalculationVersion,
    Guid? RecipeId,
    decimal? FinishedWeightGramsSnapshot,
    IReadOnlyList<MealItemRecipeIngredientResponse> RecipeIngredients);