using DiabetesDiary.Domain.Enums;

namespace DiabetesDiary.Domain.Entities;

public class InsulinType
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public InsulinKind Kind { get; set; }

    public ICollection<InsulinDose> InsulinDoses { get; set; } = new List<InsulinDose>();
}