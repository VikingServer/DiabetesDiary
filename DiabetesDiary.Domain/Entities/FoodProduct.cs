namespace DiabetesDiary.Domain.Entities;

public class FoodProduct
{
    public Guid Id { get; set; }

    public string Name { get; set; } = null!;
    public decimal CarbsPer100Grams { get; set; }

    public Guid? OwnerId { get; set; }
    public ApplicationUser? Owner { get; set; }

    public string? Source { get; set; }
    public bool IsArchived { get; set; }
}