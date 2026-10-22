using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Interfaces;
using DiabetesDiary.Dtos.GlucoseMeasurements;

namespace DiabetesDiary.Services;

public class GlucoseMeasurementService : IGlucoseMeasurementService
{
    private readonly IGlucoseMeasurementRepository _repository;

    public GlucoseMeasurementService(IGlucoseMeasurementRepository repository)
    {
        _repository = repository;
    }

    public async Task<IEnumerable<GlucoseMeasurementResponse>> GetAllAsync(Guid userId, DateTime? from, DateTime? to)
    {
        var measurements = await _repository.GetByUserIdAsync(userId, from, to);
        
        return measurements.Select(ToResponse);
    }

    public async Task<GlucoseMeasurementResponse?> GetByIdAsync(Guid id, Guid userId)
    {
        var measurement = await _repository.GetByIdForUserAsync(id, userId);
        
        return measurement is null ? null : ToResponse(measurement);
    }

    public async Task<GlucoseMeasurementResponse> CreateAsync(
        Guid userId, CreateGlucoseMeasurementRequest request)
    {
        var measurement = new GlucoseMeasurement
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Value = request.Value,
            MeasurementType = request.MeasurementType,
            DateTime = request.DateTime,
            MealId = request.MealId
        };

        await _repository.AddAsync(measurement);
        await _repository.SaveChangesAsync();

        return ToResponse(measurement);
    }

    public async Task<GlucoseMeasurementResponse?> UpdateAsync(Guid id, Guid userId, UpdateGlucoseMeasurementRequest request)
    {
        var measurement = await _repository.GetByIdForUserAsync(id, userId);
        
        if (measurement is null)
            return null;

        measurement.Value = request.Value;
        measurement.MeasurementType = request.MeasurementType;
        measurement.DateTime = request.DateTime;
        measurement.MealId = request.MealId;

        _repository.Update(measurement);
        await _repository.SaveChangesAsync();

        return ToResponse(measurement);
    }

    public async Task<bool> DeleteAsync(Guid id, Guid userId)
    {
        var measurement = await _repository.GetByIdForUserAsync(id, userId);
        
        if (measurement is null)
            return false;

        _repository.Delete(measurement);
        return await _repository.SaveChangesAsync();
    }

    private static GlucoseMeasurementResponse ToResponse(GlucoseMeasurement m) => new(m.Id, m.Value, m.MeasurementType, m.DateTime, m.MealId);
}