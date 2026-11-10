using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Interfaces;
using DiabetesDiary.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DiabetesDiary.Infrastructure.Repositories;

public class FoodProductRepository : IFoodProductRepository
{
    private readonly ApplicationDbContext _context;

    public FoodProductRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<(IReadOnlyList<FoodProduct> Items, int TotalCount)> GetAvailableAsync(Guid userId, string? search = null,
                       bool includeArchived = false,
                       int skip = 0,
                       int take = 20,
                       CancellationToken cancellationToken = default)
    {
        if (skip < 0)
            throw new ArgumentOutOfRangeException(nameof(skip));

        if (take < 1 || take > 100)
            throw new ArgumentOutOfRangeException(nameof(take));

        var query = _context.FoodProducts.AsNoTracking().Where(p => p.OwnerId == null || p.OwnerId == userId);

        if (!includeArchived)
            query = query.Where(p => !p.IsArchived);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var escapedSearch = search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

            var pattern = $"%{escapedSearch}%";

            query = query.Where(p => EF.Functions.ILike(p.Name, pattern, "\\"));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(p => p.Name)
            .ThenBy(p => p.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<FoodProduct?> GetAvailableByIdAsync(Guid id, Guid userId, CancellationToken cancellationToken = default)
    {
        return await _context.FoodProducts
            .AsNoTracking()
            .FirstOrDefaultAsync(
                p => p.Id == id && (p.OwnerId == null || p.OwnerId == userId), cancellationToken);
    }

    public async Task<FoodProduct?> GetOwnedByIdAsync(Guid id, Guid userId, CancellationToken cancellationToken = default)
    {
        return await _context.FoodProducts.FirstOrDefaultAsync(p => p.Id == id && p.OwnerId == userId, cancellationToken);
    }

    public async Task AddAsync(FoodProduct product, CancellationToken cancellationToken = default)
    {
        await _context.FoodProducts.AddAsync(product, cancellationToken);
    }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return await _context.SaveChangesAsync(cancellationToken);
    }
}