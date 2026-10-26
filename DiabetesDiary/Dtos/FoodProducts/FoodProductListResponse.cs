namespace DiabetesDiary.Dtos.FoodProducts;

public record FoodProductListResponse(IReadOnlyList<FoodProductResponse> Items, int TotalCount, int Skip, int Take);