using DiabetesDiary.Dtos.InsulinDoses;
using DiabetesDiary.Domain.Enums;

namespace DiabetesDiary.Services;

public interface IInsulinDoseService
{
    Task<IEnumerable<InsulinTypeResponse>> GetTypesAsync(InsulinKind? kind = null);
    Task<IEnumerable<InsulinDoseResponse>> GetAllAsync(Guid userId, DateTime? from, DateTime? to);

    Task<InsulinDoseResponse?> GetByIdAsync(Guid id, Guid userId);

    Task<InsulinDoseResponse> CreateAsync(Guid userId, CreateInsulinDoseRequest request);

    Task<InsulinDoseResponse?> UpdateAsync(Guid id, Guid userId, UpdateInsulinDoseRequest request);

    Task<bool> DeleteAsync(Guid id, Guid userId);
}