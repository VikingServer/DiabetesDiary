using DiabetesDiary.Domain.Enums;

namespace DiabetesDiary.Dtos.GlucoseMeasurements;

public record CreateGlucoseMeasurementRequest(decimal Value, MeasurementType MeasurementType, DateTime DateTime, Guid? MealId);