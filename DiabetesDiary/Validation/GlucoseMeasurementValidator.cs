using System.ComponentModel.DataAnnotations;
using DiabetesDiary.Domain.Enums;

namespace DiabetesDiary.Validation;

public static class GlucoseMeasurementValidator
{
    public static IEnumerable<ValidationResult> Validate(decimal value, MeasurementType measurementType, DateTime dateTime)
    {
        if (dateTime == default || dateTime.Kind != DateTimeKind.Utc)
            yield return new ValidationResult("Укажите дату и время замера с часовым поясом.", new[] { "dateTime" });

        if (value <= 0)
            yield return new ValidationResult("Значение глюкозы должно быть больше нуля.", new[] { "value" });
        else if (value > 999.9m)
            yield return new ValidationResult("Значение глюкозы не должно превышать 999.9.", new[] { "value" });
        else if (decimal.Round(value, 1) != value)
            yield return new ValidationResult("Значение глюкозы должно содержать не более одного знака после запятой.", new[] { "value" });

        if (!Enum.IsDefined(measurementType))
            yield return new ValidationResult("Указан недопустимый тип замера.", new[] { "measurementType" });
    }
}
