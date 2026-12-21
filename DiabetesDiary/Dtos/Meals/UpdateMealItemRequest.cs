using System.Text.Json.Serialization;

namespace DiabetesDiary.Dtos.Meals;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(UpdateProductMealItemRequest), "Product")]
[JsonDerivedType(typeof(UpdateManualCarbsMealItemRequest), "ManualCarbs")]
[JsonDerivedType(typeof(UpdateRecipePortionMealItemRequest), "RecipePortion")]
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

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateRecipePortionMealItemRequest(
    [property: JsonRequired] Guid RecipeId,
    [property: JsonRequired] decimal WeightGrams,
    Guid? Id = null)
    : UpdateMealItemRequest(Id)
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