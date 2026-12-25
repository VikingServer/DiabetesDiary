namespace DiabetesDiary.Domain.Entities;

public sealed class RecipePhoto
{
    public Guid RecipeId { get; set; }
    public byte[] Content { get; set; } = [];
    public string ContentType { get; set; } = null!;
    public DateTime UpdatedAt { get; set; }
}