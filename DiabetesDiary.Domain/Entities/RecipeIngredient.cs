namespace DiabetesDiary.Domain.Entities;

public class RecipeIngredient
{
    public Guid Id { get; set; }

    public Guid RecipeId { get; set; }
    public Recipe Recipe { get; set; } = null!;

    public Guid FoodProductId { get; set; }
    public FoodProduct FoodProduct { get; set; } = null!;

    public decimal WeightGrams { get; set; }

    public string ProductNameSnapshot { get; set; } = null!;
    public decimal CarbsPer100GramsSnapshot { get; set; }
}