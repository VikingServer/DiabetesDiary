using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Interfaces;
using DiabetesDiary.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class FoodProductRepositoryTests : IClassFixture<ApiFixture>
{
    private readonly ApiFixture _fixture;

    public FoodProductRepositoryTests(ApiFixture fixture)
    {
        _fixture = fixture;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task List_ReturnsAvailableProducts(
        bool includeArchived)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var repository = scope.ServiceProvider.GetRequiredService<IFoodProductRepository>();
        var ct = TestContext.Current.CancellationToken;

        var data = await SeedAsync(db, ct);

        var result = await repository.GetAvailableAsync(data.UserId, search: data.Prefix, includeArchived: includeArchived, cancellationToken: ct);

        // Первые две записи — доступные активные продукты.
        // Следующие две — доступные архивные продукты.
        var expected = data.Products.Take(includeArchived ? 4 : 2).Select(p => p.Id).OrderBy(id => id).ToArray();

        var actual = result.Items.Select(p => p.Id).OrderBy(id => id).ToArray();

        Assert.Equal(expected.Length, result.TotalCount);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task GetById_RespectsReadAndOwnershipRules()
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var repository = scope.ServiceProvider.GetRequiredService<IFoodProductRepository>();
        var ct = TestContext.Current.CancellationToken;

        var data = await SeedAsync(db, ct);

        for (var index = 0; index < data.Products.Length; index++)
        {
            var product = data.Products[index];

            var readable = await repository.GetAvailableByIdAsync(product.Id, data.UserId, ct);

            var owned = await repository.GetOwnedByIdAsync(product.Id, data.UserId, ct);

            // Первые четыре: общие и свои, включая архивные.
            Guid? expectedReadableId = index < 4 ? product.Id : null;

            // Только позиции 1 и 3 принадлежат текущему пользователю.
            Guid? expectedOwnedId = index is 1 or 3 ? product.Id : null;

            Assert.Equal(expectedReadableId, readable?.Id);
            Assert.Equal(expectedOwnedId, owned?.Id);
        }

        var unknownId = Guid.NewGuid();

        Assert.Null(await repository.GetAvailableByIdAsync(unknownId, data.UserId, ct));

        Assert.Null(await repository.GetOwnedByIdAsync(unknownId, data.UserId, ct));
    }

    [Theory]
    [InlineData("mixed", "MiXeD")]
    [InlineData("%", "%")]
    [InlineData("_", "_")]
    [InlineData("\\", "\\")]
    public async Task Search_MatchesLiteralTextIgnoringCase(
    string search,
    string stored)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IFoodProductRepository>();
        var ct = TestContext.Current.CancellationToken;

        var prefix = $"search-{Guid.NewGuid():N}-";

        var matching = new FoodProduct
        {
            Id = Guid.NewGuid(),
            Name = prefix + stored + "-tail",
            CarbsPer100Grams = 10m
        };

        var other = new FoodProduct
        {
            Id = Guid.NewGuid(),
            Name = prefix + "anything-tail",
            CarbsPer100Grams = 20m
        };

        await repository.AddAsync(matching, ct);
        await repository.AddAsync(other, ct);
        await repository.SaveChangesAsync(ct);

        var result = await repository.GetAvailableAsync(Guid.NewGuid(), search: $"  {prefix}{search}  ", cancellationToken: ct);

        Assert.Equal(1, result.TotalCount);
        Assert.Equal(matching.Id, Assert.Single(result.Items).Id);
    }

    [Fact]
    public async Task Pagination_ReturnsRequestedSliceAndTotalCount()
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var repository = scope.ServiceProvider.GetRequiredService<IFoodProductRepository>();
        var ct = TestContext.Current.CancellationToken;

        var data = await SeedAsync(db, ct);

        var page = await repository.GetAvailableAsync(
            data.UserId,
            search: data.Prefix,
            includeArchived: true,
            skip: 1,
            take: 2,
            cancellationToken: ct);

        Assert.Equal(4, page.TotalCount);

        var expectedIds = new[]{data.Products[1].Id, data.Products[2].Id};

        Assert.Equal(expectedIds, page.Items.Select(p => p.Id).ToArray());

        var emptyPage = await repository.GetAvailableAsync(
            data.UserId,
            search: data.Prefix,
            includeArchived: true,
            skip: 100,
            take: 2,
            cancellationToken: ct);

        Assert.Equal(4, emptyPage.TotalCount);
        Assert.Empty(emptyPage.Items);
    }

    [Fact]
    public async Task Product_CanBeAddedUpdatedAndArchived()
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var repository = scope.ServiceProvider.GetRequiredService<IFoodProductRepository>();
        var ct = TestContext.Current.CancellationToken;
        var data = await SeedAsync(db, ct);

        var product = new FoodProduct
        {
            Id = Guid.NewGuid(),
            Name = data.Prefix + "new",
            CarbsPer100Grams = 12.3456m,
            OwnerId = data.UserId
        };

        await repository.AddAsync(product, ct);
        Assert.True(await repository.SaveChangesAsync(ct) > 0);

        db.ChangeTracker.Clear();

        var saved = await repository.GetAvailableByIdAsync(product.Id, data.UserId, ct);

        Assert.NotNull(saved);
        Assert.Equal(12.3456m, saved.CarbsPer100Grams);
        Assert.Equal((Guid?)data.UserId, saved.OwnerId);

        var owned = await repository.GetOwnedByIdAsync(product.Id, data.UserId, ct);

        Assert.NotNull(owned);

        owned.Name = data.Prefix + "updated";
        owned.CarbsPer100Grams = 25.4321m;
        owned.Source = "Тестовые данные";
        owned.IsArchived = true;

        Assert.True(await repository.SaveChangesAsync(ct) > 0);

        db.ChangeTracker.Clear();

        var updated = await repository.GetAvailableByIdAsync(product.Id, data.UserId, ct);

        Assert.NotNull(updated);
        Assert.Equal(data.Prefix + "updated", updated.Name);
        Assert.Equal(25.4321m, updated.CarbsPer100Grams);
        Assert.Equal("Тестовые данные", updated.Source);
        Assert.True(updated.IsArchived);
    }

    private static async Task<TestData> SeedAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var userId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var prefix = $"repo-{Guid.NewGuid():N}-";

        db.Users.AddRange(
            new ApplicationUser
            {
                Id = userId,
                UserName = $"user{userId:N}"
            },
            new ApplicationUser
            {
                Id = otherUserId,
                UserName = $"user{otherUserId:N}"
            });

        FoodProduct Product(string suffix, Guid? ownerId, bool archived = false)
        {
            return new FoodProduct
            {
                Id = Guid.NewGuid(),
                Name = prefix + suffix,
                CarbsPer100Grams = 10m,
                OwnerId = ownerId,
                IsArchived = archived
            };
        }

        var products = new[]
        {
            Product("A-common", null),
            Product("B-own", userId),
            Product("C-common-archived", null, true),
            Product("D-own-archived", userId, true),
            Product("E-other", otherUserId),
            Product("F-other-archived", otherUserId, true)
        };

        db.FoodProducts.AddRange(products);
        await db.SaveChangesAsync(cancellationToken);

        // Последующие запросы читают данные из БД.
        db.ChangeTracker.Clear();

        return new TestData(userId, prefix, products);
    }

    private sealed record TestData(Guid UserId, string Prefix, FoodProduct[] Products);
}