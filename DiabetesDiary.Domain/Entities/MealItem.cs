using DiabetesDiary.Domain.Enums;

namespace DiabetesDiary.Domain.Entities;

public class MealItem
{
    public Guid Id { get; set; }

    public Guid MealId { get; set; }
    public Meal Meal { get; set; } = null!;

    public MealItemKind Kind { get; set; }

    public Guid? FoodProductId { get; set; }
    public FoodProduct? FoodProduct { get; set; }

    public string NameSnapshot { get; set; } = null!;
    public DateTime? SnapshotCreatedAt { get; set; }

    public decimal? WeightGrams { get; set; }
    public decimal? CarbsPer100GramsSnapshot { get; set; }

    public decimal CarbsGrams { get; set; }
    public int CalculationVersion { get; set; }
}