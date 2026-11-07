namespace DiabetesDiary.Dtos.Meals;

public record MealListResponse(IReadOnlyList<MealResponse> Items, int TotalCount, int Skip, int Take);