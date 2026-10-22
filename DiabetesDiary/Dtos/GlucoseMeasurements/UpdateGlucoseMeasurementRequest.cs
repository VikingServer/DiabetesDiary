using DiabetesDiary.Domain.Enums;

namespace DiabetesDiary.Dtos.GlucoseMeasurements;

public record UpdateGlucoseMeasurementRequest(decimal Value, MeasurementType MeasurementType, DateTime DateTime, Guid? MealId);