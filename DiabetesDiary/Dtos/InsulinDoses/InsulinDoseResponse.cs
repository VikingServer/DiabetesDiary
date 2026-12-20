using DiabetesDiary.Domain.Enums;

namespace DiabetesDiary.Dtos.InsulinDoses;

public record InsulinDoseResponse(Guid Id, int InsulinTypeId, DoseKind DoseKind, decimal Units, DateTime DateTime, Guid? MealId);
public record InsulinTypeResponse(int Id, string Name, InsulinKind Kind);
