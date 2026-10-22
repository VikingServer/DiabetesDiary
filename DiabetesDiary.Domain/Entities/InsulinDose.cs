using DiabetesDiary.Domain.Enums;

namespace DiabetesDiary.Domain.Entities;

public class InsulinDose
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    public int InsulinTypeId { get; set; }
    public InsulinType InsulinType { get; set; } = null!;

    public Guid? MealId { get; set; }
    public Meal? Meal { get; set; }

    public DoseKind DoseKind { get; set; }
    public decimal Units { get; set; }
    public DateTime DateTime { get; set; }
}