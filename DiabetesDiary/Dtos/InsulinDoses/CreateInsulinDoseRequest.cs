using DiabetesDiary.Domain.Enums;
using DiabetesDiary.Validation;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace DiabetesDiary.Dtos.InsulinDoses;

public record CreateInsulinDoseRequest(
    int InsulinTypeId,
    [property: JsonRequired] DoseKind DoseKind,
    decimal Units,
    DateTime DateTime,
    Guid? MealId) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
        InsulinDoseValidator.Validate(InsulinTypeId, DoseKind, Units, DateTime);
}
