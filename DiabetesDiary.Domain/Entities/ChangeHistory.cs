namespace DiabetesDiary.Domain.Entities;

public class ChangeHistory
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    public string EntityName { get; set; } = null!;
    public Guid EntityId { get; set; }
    public DateTime ChangedAt { get; set; }

    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string? ChangeDescription { get; set; }
}