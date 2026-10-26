using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class FoodProductDatabaseTests : IClassFixture<ApiFixture>
{
    private readonly ApiFixture _fixture;

    public FoodProductDatabaseTests(ApiFixture fixture)
    {
        _fixture = fixture;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public async Task CommonProducts_AllowBoundaryCarbsAndDuplicateNames(int carbs)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;

        var name = $"Тестовый продукт {Guid.NewGuid():N}";
        var first = new FoodProduct
        {
            Name = name,
            CarbsPer100Grams = carbs
        };
        var second = new FoodProduct
        {
            Name = name,
            CarbsPer100Grams = carbs
        };

        db.FoodProducts.AddRange(first, second);
        await db.SaveChangesAsync(ct);

        db.ChangeTracker.Clear();

        var saved = await db.FoodProducts.Where(p => p.Name == name).ToListAsync(ct);

        Assert.Equal(2, saved.Count);
        Assert.All(saved, product =>
        {
            Assert.Null(product.OwnerId);
            Assert.False(product.IsArchived);
            Assert.Equal((decimal)carbs, product.CarbsPer100Grams);
        });
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public async Task CarbsOutsideRange_AreRejected(int carbs)
    {
        await AssertConstraintAsync(
            new FoodProduct
            {
                Name = "Тестовый продукт",
                CarbsPer100Grams = carbs
            },
            PostgresErrorCodes.CheckViolation,
            "CK_FoodProducts_CarbsPer100Grams_Range");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task BlankName_IsRejected(string name)
    {
        await AssertConstraintAsync(
            new FoodProduct
            {
                Name = name,
                CarbsPer100Grams = 10m
            },
            PostgresErrorCodes.CheckViolation,
            "CK_FoodProducts_Name_NotBlank");
    }

    [Fact]
    public async Task UnknownOwner_IsRejected()
    {
        await AssertConstraintAsync(
            new FoodProduct
            {
                Name = "Тестовый личный продукт",
                CarbsPer100Grams = 10m,
                OwnerId = Guid.NewGuid()
            },
            PostgresErrorCodes.ForeignKeyViolation,
            "FK_FoodProducts_AspNetUsers_OwnerId");
    }

    [Fact]
    public async Task FractionalCarbs_ArePreserved()
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;

        var product = new FoodProduct
        {
            Name = "Тестовый дробный продукт",
            CarbsPer100Grams = 12.3456m,
            Source = "Вымышленные тестовые данные"
        };

        db.FoodProducts.Add(product);
        await db.SaveChangesAsync(ct);

        db.ChangeTracker.Clear();

        var saved = await db.FoodProducts.SingleAsync(p => p.Id == product.Id, ct);

        Assert.Equal(12.3456m, saved.CarbsPer100Grams);
        Assert.Equal(product.Source, saved.Source);
    }

    [Fact]
    public async Task PersonalProduct_PreventsOwnerDeletion()
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;

        var owner = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = $"foodtest{Guid.NewGuid():N}"
        };

        var product = new FoodProduct
        {
            Name = "Тестовый личный продукт",
            CarbsPer100Grams = 25m,
            OwnerId = owner.Id
        };

        db.Users.Add(owner);
        db.FoodProducts.Add(product);
        await db.SaveChangesAsync(ct);

        db.ChangeTracker.Clear();

        var saved = await db.FoodProducts.AsNoTracking().SingleAsync(p => p.Id == product.Id, ct);

        Assert.Equal((Guid?)owner.Id, saved.OwnerId);

        var savedOwner = await db.Users.SingleAsync(u => u.Id == owner.Id, ct);

        db.Users.Remove(savedOwner);

        var exception = await Assert.ThrowsAsync<DbUpdateException>(
            async () =>
            {
                await db.SaveChangesAsync(ct);
            });

        var postgresException = Assert.IsType<PostgresException>(exception.InnerException);

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, postgresException.SqlState);

        Assert.Equal("FK_FoodProducts_AspNetUsers_OwnerId", postgresException.ConstraintName);

        db.ChangeTracker.Clear();

        Assert.True(await db.Users.AnyAsync(u => u.Id == owner.Id, ct));
        Assert.True(await db.FoodProducts.AnyAsync(p => p.Id == product.Id, ct));
    }

    private async Task AssertConstraintAsync(FoodProduct product, string expectedSqlState, string expectedConstraint)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        db.FoodProducts.Add(product);

        var exception = await Assert.ThrowsAsync<DbUpdateException>(
            async () =>
            {
                await db.SaveChangesAsync(
                    TestContext.Current.CancellationToken);
            });

        var postgresException = Assert.IsType<PostgresException>(exception.InnerException);

        Assert.Equal(expectedSqlState, postgresException.SqlState);
        Assert.Equal(expectedConstraint, postgresException.ConstraintName);
    }
}