using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Enums;
using DiabetesDiary.Domain.Interfaces;
using DiabetesDiary.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class MealRepositoryTests : IClassFixture<ApiFixture>
{
    private readonly ApiFixture _fixture;
    private static readonly DateTime Boundary = new(2026, 10, 30, 12, 0, 0, DateTimeKind.Utc);

    public MealRepositoryTests(ApiFixture fixture) => _fixture = fixture;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetById_LoadsCompositionAndRejectsForeignAndMissingMeals(bool forEditing)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var repository = scope.ServiceProvider.GetRequiredService<IMealRepository>();
        var ct = TestContext.Current.CancellationToken;
        var data = await SeedAsync(db, ct);

        Task<Meal?> Read(Guid id) => forEditing ? repository.GetOwnedByIdAsync(id, data.UserId, ct)
                                                    : repository.GetByIdForUserAsync(id, data.UserId, ct);

        var saved = await Read(data.Own[0].Id);
        Assert.NotNull(saved);
        Assert.Equal(data.UserId, saved.UserId);
        var item = Assert.Single(saved.Items);
        Assert.Equal(data.Own[0].Items.Single().Id, item.Id);
        Assert.Equal(12.34m, item.CarbsGrams);
        Assert.Equal("Ручные углеводы", item.NameSnapshot);
        Assert.Null(await Read(data.Foreign.Id));
        Assert.Null(await Read(Guid.NewGuid()));

        // Контракт чтения и редактирования различается отслеживанием всего состава.
        Assert.Equal(forEditing ? EntityState.Unchanged : EntityState.Detached, db.Entry(saved).State);
        Assert.Equal(forEditing ? EntityState.Unchanged : EntityState.Detached, db.Entry(item).State);
    }

    [Fact]
    public async Task List_IsolatesUserAndIncludesDateBoundariesAndComposition()
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var repository = scope.ServiceProvider.GetRequiredService<IMealRepository>();
        var ct = TestContext.Current.CancellationToken;
        var data = await SeedAsync(db, ct);

        var all = await repository.GetByUserIdAsync(data.UserId, cancellationToken: ct);
        Assert.Equal(4, all.TotalCount);
        Assert.Equal(data.Own.Select(m => m.Id).OrderBy(id => id), all.Items.Select(m => m.Id).OrderBy(id => id));
        Assert.All(all.Items, meal =>
        {
            Assert.Equal(data.UserId, meal.UserId);
            Assert.Equal(meal.CarbsGrams, Assert.Single(meal.Items).CarbsGrams);
        });
        Assert.Empty(db.ChangeTracker.Entries());

        var exact = await repository.GetByUserIdAsync(data.UserId, Boundary, Boundary, cancellationToken: ct);
        Assert.Equal(2, exact.TotalCount);
        Assert.Equal(data.Own.Skip(1).Take(2).Select(m => m.Id).OrderBy(id => id), exact.Items.Select(m => m.Id).OrderBy(id => id));

        var from = await repository.GetByUserIdAsync(data.UserId, from: Boundary, cancellationToken: ct);
        Assert.Equal(3, from.TotalCount);
        Assert.Equal(data.Own.Skip(1).Select(m => m.Id).OrderBy(id => id), from.Items.Select(m => m.Id).OrderBy(id => id));

        var to = await repository.GetByUserIdAsync(data.UserId, to: Boundary, cancellationToken: ct);
        Assert.Equal(3, to.TotalCount);
        Assert.Equal(data.Own.Take(3).Select(m => m.Id).OrderBy(id => id), to.Items.Select(m => m.Id).OrderBy(id => id));
    }

    [Fact]
    public async Task Pagination_UsesStableOrderAndCountsFilteredMealsBeforePaging()
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var repository = scope.ServiceProvider.GetRequiredService<IMealRepository>();
        var ct = TestContext.Current.CancellationToken;
        var data = await SeedAsync(db, ct);
        var expected = data.Own.Where(m => m.DateTime >= Boundary)
            .OrderByDescending(m => m.DateTime).ThenBy(m => m.Id).Select(m => m.Id).ToArray();
        var actual = new List<Guid>();

        // Одинаковые даты попадают на разные страницы: пропусков и повторов быть не должно.
        for (var skip = 0; skip < expected.Length; skip++)
        {
            var page = await repository.GetByUserIdAsync(data.UserId, from: Boundary, skip: skip, take: 1, cancellationToken: ct);
            Assert.Equal(3, page.TotalCount);
            actual.Add(Assert.Single(page.Items).Id);
        }
        Assert.Equal(expected, actual);

        var beyond = await repository.GetByUserIdAsync(data.UserId, from: Boundary, skip: 3, take: 1, cancellationToken: ct);
        Assert.Equal(3, beyond.TotalCount);
        Assert.Empty(beyond.Items);
    }

    [Fact]
    public async Task Composition_CanBeCreatedEditedAndDeletedThroughRepository()
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var repository = scope.ServiceProvider.GetRequiredService<IMealRepository>();
        var ct = TestContext.Current.CancellationToken;
        var meal = CreateMeal(Guid.NewGuid(), Boundary);
        var keptId = meal.Items.Single().Id;
        var removed = CreateItem(1m);
        meal.Items.Add(removed);
        meal.CarbsGrams = 13.34m;

        await repository.AddAsync(meal, ct);
        await repository.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        var editable = await repository.GetOwnedByIdAsync(meal.Id, meal.UserId, ct);
        Assert.NotNull(editable);
        Assert.Equal(2, editable.Items.Count);
        editable.Items.Single(i => i.Id == keptId).CarbsGrams = 20m;
        editable.Items.Remove(editable.Items.Single(i => i.Id == removed.Id));
        var added = CreateItem(5m);
        // У нового элемента отслеживаемой коллекции ключ генерирует EF.
        added.Id = Guid.Empty;
        editable.Items.Add(added);
        editable.CarbsGrams = 25m;
        editable.Description = "Исправленный приём пищи";
        await repository.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        var saved = await repository.GetByIdForUserAsync(meal.Id, meal.UserId, ct);
        Assert.NotNull(saved);
        Assert.Equal(25m, saved.CarbsGrams);
        Assert.Equal("Исправленный приём пищи", saved.Description);
        Assert.Equal(new[] { keptId, added.Id }.OrderBy(id => id), saved.Items.Select(i => i.Id).OrderBy(id => id));
        Assert.Equal(20m, saved.Items.Single(i => i.Id == keptId).CarbsGrams);
        Assert.Equal(5m, saved.Items.Single(i => i.Id == added.Id).CarbsGrams);
        Assert.False(await db.MealItems.AnyAsync(i => i.Id == removed.Id, ct));

        editable = await repository.GetOwnedByIdAsync(meal.Id, meal.UserId, ct);
        Assert.NotNull(editable);
        repository.Delete(editable);
        await repository.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        Assert.Null(await repository.GetByIdForUserAsync(meal.Id, meal.UserId, ct));
        Assert.False(await db.MealItems.AnyAsync(i => i.MealId == meal.Id, ct));
    }

    private static async Task<(Guid UserId, Meal[] Own, Meal Foreign)> SeedAsync(
        ApplicationDbContext db, CancellationToken ct)
    {
        var userId = Guid.NewGuid();
        var own = new[]
        {
            CreateMeal(userId, Boundary.AddMinutes(-1)),
            CreateMeal(userId, Boundary),
            CreateMeal(userId, Boundary),
            CreateMeal(userId, Boundary.AddMinutes(1))
        };
        var foreign = CreateMeal(Guid.NewGuid(), Boundary);
        db.Meals.AddRange(own);
        db.Meals.Add(foreign);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return (userId, own, foreign);
    }

    private static Meal CreateMeal(Guid userId, DateTime dateTime) => new()
    {
        Id = Guid.NewGuid(),
        UserId = userId,
        DateTime = dateTime,
        MealType = MealType.Lunch,
        CarbsGrams = 12.34m,
        Items = new List<MealItem> { CreateItem(12.34m) }
    };

    private static MealItem CreateItem(decimal carbs) => new()
    {
        Id = Guid.NewGuid(),
        Kind = MealItemKind.ManualCarbs,
        NameSnapshot = "Ручные углеводы",
        CarbsGrams = carbs,
        CalculationVersion = 1
    };
}
