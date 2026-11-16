using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Enums;
using DiabetesDiary.Domain.Interfaces;
using DiabetesDiary.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DiabetesDiary.Infrastructure.Repositories;

public class InsulinTypeRepository(ApplicationDbContext context) : IInsulinTypeRepository
{
    public Task<bool> ExistsAsync(int id) => context.InsulinTypes.AnyAsync(t => t.Id == id);

    public async Task<IEnumerable<InsulinType>> GetAllAsync(InsulinKind? kind = null)
    {
        var query = context.InsulinTypes.AsNoTracking();

        if (kind.HasValue)
            query = query.Where(type => type.Kind == kind.Value);

        return await query.OrderBy(type => type.Name).ToListAsync();
    }
}
