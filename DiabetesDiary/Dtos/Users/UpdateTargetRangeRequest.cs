using System.ComponentModel.DataAnnotations;

namespace DiabetesDiary.Dtos.Users;

public record UpdateTargetRangeRequest(decimal TargetMin, decimal TargetMax) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        const string positiveMessage = "Границы целевого диапазона должны быть больше нуля.";

        if (TargetMin <= 0)
        {
            yield return new ValidationResult(positiveMessage, new[] { "targetMin" });
        }

        if (TargetMax <= 0)
        {
            yield return new ValidationResult(positiveMessage, new[] { "targetMax" });
        }

        if (TargetMin > 0 && TargetMax > 0 && TargetMin >= TargetMax)
        {
            yield return new ValidationResult("Нижняя граница целевого диапазона должна быть меньше верхней.", new[] { "targetMin" });
        }
    }
}