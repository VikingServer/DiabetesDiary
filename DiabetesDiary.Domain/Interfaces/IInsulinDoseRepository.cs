using DiabetesDiary.Domain.Entities;

namespace DiabetesDiary.Domain.Interfaces;

public interface IInsulinDoseRepository : IRepository<InsulinDose>
{
    Task<IEnumerable<InsulinDose>> GetByUserIdAsync(
        Guid userId, DateTime? from = null, DateTime? to = null);

    Task<InsulinDose?> GetByIdForUserAsync(Guid id, Guid userId);
}