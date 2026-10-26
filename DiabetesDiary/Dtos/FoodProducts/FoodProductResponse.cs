namespace DiabetesDiary.Dtos.FoodProducts;

public record FoodProductResponse(
    Guid Id,
    string Name,
    decimal CarbsPer100Grams,
    Guid? OwnerId,
    string? Source,
    bool IsArchived);