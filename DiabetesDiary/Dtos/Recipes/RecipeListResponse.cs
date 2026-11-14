namespace DiabetesDiary.Dtos.Recipes;

public sealed record RecipeListResponse(IReadOnlyList<RecipeResponse> Items, int TotalCount, int Skip, int Take);