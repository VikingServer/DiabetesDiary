using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using DiabetesDiary.Validation;

namespace DiabetesDiary.Dtos.Recipes;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateRecipeRequest(
    [property: JsonRequired] string? Name,
    [property: JsonRequired] decimal FinishedWeightGrams,
    [property: JsonRequired] IReadOnlyList<UpdateRecipeIngredientRequest?>? Ingredients)
    : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        return RecipeValidator.Validate(this);
    }
}