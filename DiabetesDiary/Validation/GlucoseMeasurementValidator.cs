using System.ComponentModel.DataAnnotations;
using DiabetesDiary.Domain.Enums;

namespace DiabetesDiary.Validation;

public static class GlucoseMeasurementValidator
{
    public static IEnumerable<ValidationResult> Validate(decimal value, MeasurementType measurementType)
    {
        if (value <= 0)
        {
            yield return new ValidationResult("Значение глюкозы должно быть больше нуля.", new[] { "value" });
        }

        if (!Enum.IsDefined(measurementType))
        {
            yield return new ValidationResult("Указан недопустимый тип замера.", new[] { "measurementType" });
        }
    }
}