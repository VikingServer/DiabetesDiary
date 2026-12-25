namespace DiabetesDiary.Dtos.Meals;

public record MealItemRecipeIngredientResponse(Guid Id, Guid FoodProductId, string ProductNameSnapshot, decimal WeightGramsSnapshot,
                                               decimal CarbsPer100GramsSnapshot);