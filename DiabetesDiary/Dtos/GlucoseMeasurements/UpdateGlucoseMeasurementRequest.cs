using DiabetesDiary.Domain.Enums;
using DiabetesDiary.Validation;
using System.ComponentModel.DataAnnotations;

namespace DiabetesDiary.Dtos.GlucoseMeasurements;

public record UpdateGlucoseMeasurementRequest(decimal Value, MeasurementType MeasurementType, DateTime DateTime, Guid? MealId) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        return GlucoseMeasurementValidator.Validate(Value, MeasurementType, DateTime);
    }
}
