using System.Security.Cryptography;
using DiabetesDiary.Domain.Enums;
using DiabetesDiary.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Testcontainers.PostgreSql;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class MealMigrationTests
{
    [Fact]
    public async Task AddMealItemRecipeIngredients_PreservesExistingComposition()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:16-alpine").WithPassword(Convert.ToHexString(RandomNumberGenerator.GetBytes(32))).Build();
        await postgres.StartAsync(ct);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(postgres.GetConnectionString()).Options;
        await using var db = new ApplicationDbContext(options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261109105724_AddRecipes", ct);
        var mealId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var date = new DateTime(2026, 11, 14, 12, 0, 0, DateTimeKind.Utc);
        // Текущая EF-модель содержит поля, которых ещё нет в предыдущей схеме.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Meals" ("Id", "UserId", "DateTime", "CarbsGrams", "MealType", "CarbsGramsPerBreadUnit")
            VALUES ({mealId}, {userId}, {date}, 36.25, 'Lunch', 12);
            INSERT INTO "MealItems" ("Id", "MealId", "Kind", "NameSnapshot", "CarbsGrams", "CalculationVersion")
            VALUES ({itemId}, {mealId}, 'ManualCarbs', 'Сохранённая строка', 36.25, 1);
            """, ct);

        await migrator.MigrateAsync(cancellationToken: ct);

        var meal = await db.Meals.Include(m => m.Items).SingleAsync(m => m.Id == mealId, ct);
        Assert.Equal(userId, meal.UserId);
        Assert.Equal(date, meal.DateTime);
        Assert.Equal(36.25m, meal.CarbsGrams);
        Assert.Equal(12m, meal.CarbsGramsPerBreadUnit);

        var item = Assert.Single(meal.Items);
        Assert.Equal(itemId, item.Id);
        Assert.Equal(MealItemKind.ManualCarbs, item.Kind);
        Assert.Equal("Сохранённая строка", item.NameSnapshot);
        Assert.Equal(meal.CarbsGrams, item.CarbsGrams);
        Assert.Equal(1, item.CalculationVersion);
        Assert.Null(item.RecipeId);
        Assert.Null(item.FinishedWeightGramsSnapshot);
        Assert.False(await db.MealItemRecipeIngredients.AnyAsync(ct));
    }

    [Fact]
    public async Task AddMealItems_PreservesHistoricalMealsAndCreatesManualComposition()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:16-alpine").WithDatabase("diabetes_diary_tests").WithUsername("test_user").WithPassword(Convert.ToHexString(RandomNumberGenerator.GetBytes(32))).Build();
        await postgres.StartAsync(ct);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(postgres.GetConnectionString()).Options;
        await using var db = new ApplicationDbContext(options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261024163529_AddFoodProducts", ct);

        var userId = Guid.NewGuid();
        var dateTime = new DateTime(2026, 10, 24, 12, 30, 0, DateTimeKind.Utc);
        var expected = new Dictionary<Guid, decimal> { [Guid.NewGuid()] = 0m, [Guid.NewGuid()] = 36.25m, [Guid.NewGuid()] = 1000m };
        foreach (var (id, carbs) in expected)
        {
            // Текущая EF-модель не подходит для INSERT в историческую схему.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "Meals" ("Id", "UserId", "DateTime", "CarbsGrams", "Description", "MealType")
                VALUES ({id}, {userId}, {dateTime}, {carbs}, 'Старый приём пищи', 'Lunch');
                """, ct);
        }

        await migrator.MigrateAsync(cancellationToken: ct);

        var meals = await db.Meals.Include(meal => meal.Items).ToListAsync(ct);
        Assert.Equal(expected.Count, meals.Count);

        foreach (var meal in meals)
        {
            Assert.Equal(userId, meal.UserId);
            Assert.Equal(dateTime, meal.DateTime);
            Assert.Equal("Старый приём пищи", meal.Description);
            Assert.Equal(MealType.Lunch, meal.MealType);
            Assert.Equal(expected[meal.Id], meal.CarbsGrams);
            Assert.Equal(12m, meal.CarbsGramsPerBreadUnit);

            var item = Assert.Single(meal.Items);
            Assert.NotEqual(Guid.Empty, item.Id);
            Assert.Equal(MealItemKind.ManualCarbs, item.Kind);
            Assert.Equal(meal.CarbsGrams, item.CarbsGrams);
            Assert.Equal("Углеводы до перехода на состав", item.NameSnapshot);
            Assert.Equal(1, item.CalculationVersion);
            Assert.Null(item.FoodProductId);
            Assert.Null(item.WeightGrams);
            Assert.Null(item.CarbsPer100GramsSnapshot);
            Assert.Null(item.SnapshotCreatedAt);
            Assert.Null(item.RecipeId);
            Assert.Null(item.FinishedWeightGramsSnapshot);
            Assert.Empty(item.RecipeIngredients);
        }
    }
}
