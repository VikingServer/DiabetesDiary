using System.Text.Json.Serialization;

namespace DiabetesDiary.Dtos.Meals;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(CreateProductMealItemRequest), "Product")]
[JsonDerivedType(typeof(CreateManualCarbsMealItemRequest), "ManualCarbs")]
[JsonDerivedType(typeof(CreateRecipePortionMealItemRequest), "RecipePortion")]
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

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateRecipePortionMealItemRequest(
    [property: JsonRequired] Guid RecipeId,
    [property: JsonRequired] decimal WeightGrams)
    : CreateMealItemRequest
{
    private decimal? _finishedWeightGrams;

    internal bool HasFinishedWeightGrams { get; private set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? FinishedWeightGrams
    {
        get => _finishedWeightGrams;
        init
        {
            _finishedWeightGrams = value;
            HasFinishedWeightGrams = true;
        }
    }
}