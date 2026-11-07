using DiabetesDiary.Domain.Enums;

namespace DiabetesDiary.Dtos.Meals;

public record MealResponse(
    Guid Id,
    DateTime DateTime,
    MealType MealType,
    string? Description,
    decimal CarbsGrams,
    decimal CarbsGramsPerBreadUnit,
    decimal BreadUnits,
    IReadOnlyList<MealItemResponse> Items);