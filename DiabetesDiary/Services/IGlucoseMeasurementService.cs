using DiabetesDiary.Dtos.GlucoseMeasurements;

namespace DiabetesDiary.Services;

public interface IGlucoseMeasurementService
{
    Task<IEnumerable<GlucoseMeasurementResponse>> GetAllAsync(Guid userId, DateTime? from, DateTime? to);

    Task<GlucoseMeasurementResponse?> GetByIdAsync(Guid id, Guid userId);

    Task<GlucoseMeasurementResponse> CreateAsync(Guid userId, CreateGlucoseMeasurementRequest request);

    Task<GlucoseMeasurementResponse?> UpdateAsync(Guid id, Guid userId, UpdateGlucoseMeasurementRequest request);

    Task<bool> DeleteAsync(Guid id, Guid userId);
}