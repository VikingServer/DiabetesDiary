namespace DiabetesDiary.Domain.Entities;

public class MealItemRecipeIngredient
{
    public Guid Id { get; set; }

    public Guid MealItemId { get; set; }
    public MealItem MealItem { get; set; } = null!;

    public Guid FoodProductId { get; set; }
    public FoodProduct FoodProduct { get; set; } = null!;

    public string ProductNameSnapshot { get; set; } = null!;
    public decimal WeightGramsSnapshot { get; set; }
    public decimal CarbsPer100GramsSnapshot { get; set; }
}
