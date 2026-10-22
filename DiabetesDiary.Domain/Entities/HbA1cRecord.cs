namespace DiabetesDiary.Domain.Entities;

public class HbA1cRecord
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    public decimal Value { get; set; }
    public DateOnly TestDate { get; set; }
    public string? Notes { get; set; }
}