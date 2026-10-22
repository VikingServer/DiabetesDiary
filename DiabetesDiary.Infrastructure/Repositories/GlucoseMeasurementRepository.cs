using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Interfaces;
using DiabetesDiary.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DiabetesDiary.Infrastructure.Repositories;

public class GlucoseMeasurementRepository
    : Repository<GlucoseMeasurement>, IGlucoseMeasurementRepository
{
    public GlucoseMeasurementRepository(ApplicationDbContext context) : base(context)
    {
    }

    public async Task<IEnumerable<GlucoseMeasurement>> GetByUserIdAsync(
        Guid userId, DateTime? from = null, DateTime? to = null)
    {
        var query = DbSet.Where(g => g.UserId == userId);

        if (from.HasValue)
            query = query.Where(g => g.DateTime >= from.Value);

        if (to.HasValue)
            query = query.Where(g => g.DateTime <= to.Value);

        return await query.OrderByDescending(g => g.DateTime).ToListAsync();
    }

    public async Task<GlucoseMeasurement?> GetByIdForUserAsync(Guid id, Guid userId) =>
        await DbSet.FirstOrDefaultAsync(g => g.Id == id && g.UserId == userId);
}