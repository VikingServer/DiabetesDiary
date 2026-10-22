using DiabetesDiary.Domain.Enums;

namespace DiabetesDiary.Dtos.GlucoseMeasurements;

public record GlucoseMeasurementResponse(Guid Id, decimal Value, MeasurementType MeasurementType, DateTime DateTime, Guid? MealId);