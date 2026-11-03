using System.Text.Json.Serialization;

namespace DiabetesDiary.Dtos.Meals;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(CreateProductMealItemRequest), "Product")]
[JsonDerivedType(typeof(CreateManualCarbsMealItemRequest), "ManualCarbs")]
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record CreateMealItemRequest;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateProductMealItemRequest(
    [property: JsonRequired] Guid FoodProductId,
    [property: JsonRequired] decimal WeightGrams)
    : CreateMealItemRequest;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateManualCarbsMealItemRequest(
    [property: JsonRequired] string Name,
    [property: JsonRequired] decimal CarbsGrams)
    : CreateMealItemRequest;