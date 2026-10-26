using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using DiabetesDiary.Validation;

namespace DiabetesDiary.Dtos.FoodProducts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record UpdateFoodProductRequest(
    [property: JsonRequired] string Name,
    [property: JsonRequired] decimal CarbsPer100Grams,
    string? Source = null) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        return FoodProductValidator.Validate(Name, CarbsPer100Grams, Source);
    }
}
