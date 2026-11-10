namespace DiabetesDiary.Domain.Entities;

public class Recipe
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;

    public string Name { get; set; } = null!;
    public decimal FinishedWeightGrams { get; set; }
    public bool IsArchived { get; set; }

    public ICollection<RecipeIngredient> Ingredients { get; set; } = new List<RecipeIngredient>();
}