using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Enums;

namespace DiabetesDiary.Domain.Interfaces;

public interface IInsulinTypeRepository
{
    Task<bool> ExistsAsync(int id);
    Task<IEnumerable<InsulinType>> GetAllAsync(InsulinKind? kind = null);
}
