using DiabetesDiary.Domain.Enums;

namespace DiabetesDiary.Domain.Entities;

public class GlucoseMeasurement
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    public Guid? MealId { get; set; }
    public Meal? Meal { get; set; }

    public decimal Value { get; set; }
    public MeasurementType MeasurementType { get; set; }
    public DateTime DateTime { get; set; }
}