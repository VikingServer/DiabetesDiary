using DiabetesDiary.Domain.Entities;

namespace DiabetesDiary.Domain.Interfaces;

public interface IGlucoseMeasurementRepository : IRepository<GlucoseMeasurement>
{
    Task<IEnumerable<GlucoseMeasurement>> GetByUserIdAsync(
        Guid userId, DateTime? from = null, DateTime? to = null);

    Task<GlucoseMeasurement?> GetByIdForUserAsync(Guid id, Guid userId);
}