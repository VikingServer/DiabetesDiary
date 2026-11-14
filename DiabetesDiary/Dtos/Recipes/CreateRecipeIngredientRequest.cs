using System.Text.Json.Serialization;

namespace DiabetesDiary.Dtos.Recipes;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateRecipeIngredientRequest(
    [property: JsonRequired] Guid FoodProductId,
    [property: JsonRequired] decimal WeightGrams);