using System.Text.Json.Serialization;

namespace DiabetesDiary.Dtos.Meals;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(UpdateProductMealItemRequest), "Product")]
[JsonDerivedType(typeof(UpdateManualCarbsMealItemRequest), "ManualCarbs")]
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record UpdateMealItemRequest(Guid? Id = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateProductMealItemRequest(
    [property: JsonRequired] Guid FoodProductId,
    [property: JsonRequired] decimal WeightGrams,
    Guid? Id = null)
    : UpdateMealItemRequest(Id);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateManualCarbsMealItemRequest(
    [property: JsonRequired] string Name,
    [property: JsonRequired] decimal CarbsGrams,
    Guid? Id = null)
    : UpdateMealItemRequest(Id);