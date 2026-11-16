using System.ComponentModel.DataAnnotations;
using DiabetesDiary.Domain.Enums;

namespace DiabetesDiary.Validation;

public static class InsulinDoseValidator
{
    public static IEnumerable<ValidationResult> Validate(int insulinTypeId, DoseKind doseKind, decimal units, DateTime dateTime)
    {
        if (insulinTypeId <= 0)
            yield return new ValidationResult("Укажите тип инсулина.", new[] { "insulinTypeId" });
        if (!Enum.IsDefined(doseKind))
            yield return new ValidationResult("Указан недопустимый вид дозы.", new[] { "doseKind" });
        if (units <= 0 || units > 999.9m || decimal.Round(units, 1) != units)
            yield return new ValidationResult("Количество единиц должно быть от 0.1 до 999.9 и содержать не более одного знака после запятой.", new[] { "units" });
        if (dateTime == default || dateTime.Kind != DateTimeKind.Utc)
            yield return new ValidationResult("Укажите дату и время с часовым поясом.", new[] { "dateTime" });
    }
}
