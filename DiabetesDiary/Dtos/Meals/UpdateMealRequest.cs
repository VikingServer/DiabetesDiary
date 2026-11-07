using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using DiabetesDiary.Domain.Enums;
using DiabetesDiary.Validation;

namespace DiabetesDiary.Dtos.Meals;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateMealRequest(
    [property: JsonRequired] DateTime DateTime,
    [property: JsonRequired] MealType MealType,
    [property: JsonRequired] IReadOnlyList<UpdateMealItemRequest?>? Items,
    string? Description = null) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        return MealValidator.Validate(this);
    }
}