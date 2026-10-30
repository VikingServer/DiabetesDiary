using DiabetesDiary.Domain.Enums;

namespace DiabetesDiary.Domain.Entities;

public class Meal
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    public DateTime DateTime { get; set; }
    public decimal CarbsGrams { get; set; }
    public string? Description { get; set; }
    public MealType MealType { get; set; }
    public decimal CarbsGramsPerBreadUnit { get; set; } = 12m;
    public ICollection<MealItem> Items { get; set; } = new List<MealItem>();
    public ICollection<InsulinDose> InsulinDoses { get; set; } = new List<InsulinDose>();
    public ICollection<GlucoseMeasurement> GlucoseMeasurements { get; set; } = new List<GlucoseMeasurement>();
}