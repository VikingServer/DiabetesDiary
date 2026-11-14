using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Enums;
using DiabetesDiary.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class MealRecipePortionDatabaseTests : IClassFixture<ApiFixture>
{
    private readonly ApiFixture _fixture;

    public MealRecipePortionDatabaseTests(ApiFixture fixture) => _fixture = fixture;

    [Theory]
    [InlineData("0.01", "0.01", "0.01", "0")]
    [InlineData("5000", "100000", "100000", "100")]
    public async Task BoundaryValues_ArePreserved(string weight, string finishedWeight, string ingredientWeight, string nutrition)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var item = CreatePortion();
        var row = Assert.Single(item.RecipeIngredients);
        item.WeightGrams = decimal.Parse(weight, System.Globalization.CultureInfo.InvariantCulture);
        item.FinishedWeightGramsSnapshot = decimal.Parse(finishedWeight, System.Globalization.CultureInfo.InvariantCulture);
        row.WeightGramsSnapshot = decimal.Parse(ingredientWeight, System.Globalization.CultureInfo.InvariantCulture);
        row.CarbsPer100GramsSnapshot = decimal.Parse(nutrition, System.Globalization.CultureInfo.InvariantCulture);
        db.MealItems.Add(item);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        var saved = await db.MealItems.Include(i => i.RecipeIngredients).SingleAsync(i => i.Id == item.Id, ct);
        Assert.Equal(item.WeightGrams, saved.WeightGrams);
        Assert.Equal(item.FinishedWeightGramsSnapshot, saved.FinishedWeightGramsSnapshot);
        var savedRow = Assert.Single(saved.RecipeIngredients);
        Assert.Equal(row.WeightGramsSnapshot, savedRow.WeightGramsSnapshot);
        Assert.Equal(row.CarbsPer100GramsSnapshot, savedRow.CarbsPer100GramsSnapshot);
    }

    [Fact]
    public async Task Portion_PreservesSnapshotsAfterSourceChanges_AndMealDeletionCascades()
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var item = CreatePortion();
        var snapshot = Assert.Single(item.RecipeIngredients);
        db.MealItems.Add(item);
        await db.SaveChangesAsync(ct);

        item.Recipe!.Name = "Изменённый рецепт";
        item.Recipe.FinishedWeightGrams = 999m;
        snapshot.FoodProduct.Name = "Изменённый продукт";
        snapshot.FoodProduct.CarbsPer100Grams = 90m;
        snapshot.FoodProduct.IsArchived = true;
        item.Recipe.IsArchived = true;
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        var saved = await db.MealItems.Include(i => i.RecipeIngredients).SingleAsync(i => i.Id == item.Id, ct);
        Assert.Equal(item.RecipeId, saved.RecipeId);
        Assert.Equal("Тестовая порция", saved.NameSnapshot);
        Assert.Equal(150.25m, saved.WeightGrams);
        Assert.Equal(600.50m, saved.FinishedWeightGramsSnapshot);
        Assert.Equal(item.SnapshotCreatedAt, saved.SnapshotCreatedAt);
        Assert.Equal(1, saved.CalculationVersion);
        Assert.Equal(15m, saved.CarbsGrams);
        var row = Assert.Single(saved.RecipeIngredients);
        Assert.Equal(snapshot.Id, row.Id);
        Assert.Equal("Тестовый продукт", row.ProductNameSnapshot);
        Assert.Equal(123.45m, row.WeightGramsSnapshot);
        Assert.Equal(12.34m, row.CarbsPer100GramsSnapshot);

        Assert.Equal(1, await db.Meals.Where(m => m.Id == item.MealId).ExecuteDeleteAsync(ct));
        Assert.False(await db.MealItems.AnyAsync(i => i.Id == item.Id, ct));
        Assert.False(await db.MealItemRecipeIngredients.AnyAsync(i => i.MealItemId == item.Id, ct));
        Assert.True(await db.Recipes.AnyAsync(r => r.Id == item.RecipeId, ct));
        Assert.True(await db.FoodProducts.AnyAsync(p => p.Id == snapshot.FoodProductId, ct));
    }

    [Theory]
    [InlineData("recipe-null")]
    [InlineData("snapshot-null")]
    [InlineData("weight-null")]
    [InlineData("weight-zero")]
    [InlineData("weight-above")]
    [InlineData("finished-null")]
    [InlineData("finished-zero")]
    [InlineData("finished-above")]
    [InlineData("portion-above-finished")]
    [InlineData("product-reference")]
    [InlineData("product-nutrition")]
    [InlineData("product-with-recipe")]
    [InlineData("manual-with-finished")]
    public async Task InvalidKindFields_RejectEntireGraph(string scenario)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var item = CreatePortion();
        switch (scenario)
        {
            case "recipe-null": item.Recipe = null; item.RecipeId = null; break;
            case "snapshot-null": item.SnapshotCreatedAt = null; break;
            case "weight-null": item.WeightGrams = null; break;
            case "weight-zero": item.WeightGrams = 0m; break;
            case "weight-above": item.WeightGrams = 5000.01m; break;
            case "finished-null": item.FinishedWeightGramsSnapshot = null; break;
            case "finished-zero": item.FinishedWeightGramsSnapshot = 0m; break;
            case "finished-above": item.FinishedWeightGramsSnapshot = 100000.01m; break;
            case "portion-above-finished": item.FinishedWeightGramsSnapshot = 100m; break;
            case "product-reference": item.FoodProduct = item.RecipeIngredients.Single().FoodProduct; break;
            case "product-nutrition": item.CarbsPer100GramsSnapshot = 1m; break;
            case "product-with-recipe":
                item.Kind = MealItemKind.Product;
                item.FoodProduct = item.RecipeIngredients.Single().FoodProduct;
                item.CarbsPer100GramsSnapshot = 12.34m;
                item.FinishedWeightGramsSnapshot = null;
                break;
            case "manual-with-finished":
                item.Kind = MealItemKind.ManualCarbs;
                item.Recipe = null; item.RecipeId = null;
                item.WeightGrams = null; item.SnapshotCreatedAt = null;
                break;
            default: throw new ArgumentOutOfRangeException(nameof(scenario));
        }
        db.MealItems.Add(item);
        await AssertSaveFailsAsync(db, PostgresErrorCodes.CheckViolation, "CK_MealItems_KindFields");
        db.ChangeTracker.Clear();
        Assert.False(await db.Meals.AnyAsync(m => m.Id == item.MealId, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("name", "CK_MealItemRecipeIngredients_ProductNameSnapshot_NotBlank")]
    [InlineData("weight-zero", "CK_MealItemRecipeIngredients_WeightGramsSnapshot_Range")]
    [InlineData("weight-above", "CK_MealItemRecipeIngredients_WeightGramsSnapshot_Range")]
    [InlineData("carbs-negative", "CK_MealItemRecipeIngredients_CarbsPer100GramsSnapshot_Range")]
    [InlineData("carbs-above", "CK_MealItemRecipeIngredients_CarbsPer100GramsSnapshot_Range")]
    public async Task InvalidIngredient_RejectsEntireGraph(string scenario, string constraint)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var item = CreatePortion();
        var row = Assert.Single(item.RecipeIngredients);
        switch (scenario)
        {
            case "name": row.ProductNameSnapshot = "   "; break;
            case "weight-zero": row.WeightGramsSnapshot = 0m; break;
            case "weight-above": row.WeightGramsSnapshot = 100000.01m; break;
            case "carbs-negative": row.CarbsPer100GramsSnapshot = -0.01m; break;
            case "carbs-above": row.CarbsPer100GramsSnapshot = 100.01m; break;
            default: throw new ArgumentOutOfRangeException(nameof(scenario));
        }
        db.MealItems.Add(item);
        await AssertSaveFailsAsync(db, PostgresErrorCodes.CheckViolation, constraint);
        db.ChangeTracker.Clear();
        Assert.False(await db.Meals.AnyAsync(m => m.Id == item.MealId, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UsedSource_CannotBeDeleted(bool deleteRecipe)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var item = CreatePortion();
        db.MealItems.Add(item);
        await db.SaveChangesAsync(ct);
        var productId = item.RecipeIngredients.Single().FoodProductId;
        // Продукт используется только снимком порции, чтобы проверить именно новый FK.
        var exception = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            if (deleteRecipe)
                await db.Recipes.Where(r => r.Id == item.RecipeId).ExecuteDeleteAsync(ct);
            else
                await db.FoodProducts.Where(p => p.Id == productId).ExecuteDeleteAsync(ct);
        });
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, exception.SqlState);
        Assert.Equal(deleteRecipe ? "FK_MealItems_Recipes_RecipeId" : "FK_MealItemRecipeIngredients_FoodProducts_FoodProductId", exception.ConstraintName);
        Assert.True(await db.MealItems.AnyAsync(i => i.Id == item.Id, ct));
    }

    private static MealItem CreatePortion()
    {
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = $"portion-{Guid.NewGuid():N}" };
        var recipe = new Recipe { Id = Guid.NewGuid(), User = user, UserId = user.Id, Name = "Тестовый рецепт", FinishedWeightGrams = 600.50m };
        var product = new FoodProduct { Id = Guid.NewGuid(), Name = "Тестовый продукт", CarbsPer100Grams = 12.34m };
        var meal = new Meal { Id = Guid.NewGuid(), UserId = user.Id, DateTime = new DateTime(2026, 11, 14, 12, 0, 0, DateTimeKind.Utc), MealType = MealType.Lunch, CarbsGrams = 15m };
        var item = new MealItem
        {
            Id = Guid.NewGuid(), Meal = meal, MealId = meal.Id, Kind = MealItemKind.RecipePortion,
            Recipe = recipe, RecipeId = recipe.Id, NameSnapshot = "Тестовая порция",
            SnapshotCreatedAt = meal.DateTime, WeightGrams = 150.25m, FinishedWeightGramsSnapshot = 600.50m,
            CarbsGrams = 15m, CalculationVersion = 1
        };
        item.RecipeIngredients.Add(new MealItemRecipeIngredient
        {
            Id = Guid.NewGuid(), MealItem = item, MealItemId = item.Id,
            FoodProduct = product, FoodProductId = product.Id, ProductNameSnapshot = product.Name,
            WeightGramsSnapshot = 123.45m, CarbsPer100GramsSnapshot = product.CarbsPer100Grams
        });
        return item;
    }

    private static async Task AssertSaveFailsAsync(ApplicationDbContext db, string code, string constraint)
    {
        var exception = await Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync(TestContext.Current.CancellationToken));
        var postgres = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(code, postgres.SqlState);
        Assert.Equal(constraint, postgres.ConstraintName);
    }
}
