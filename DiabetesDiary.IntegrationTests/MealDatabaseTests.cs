using System.Globalization;
using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Enums;
using DiabetesDiary.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class MealDatabaseTests : IClassFixture<ApiFixture>
{
    private readonly ApiFixture _fixture;

    public MealDatabaseTests(ApiFixture fixture) => _fixture = fixture;

    private static readonly DateTime SnapshotTime = new(2026, 10, 29, 12, 30, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("Meals", "CarbsGrams")]
    [InlineData("Meals", "CarbsGramsPerBreadUnit")]
    [InlineData("MealItems", "WeightGrams")]
    [InlineData("MealItems", "CarbsPer100GramsSnapshot")]
    [InlineData("MealItems", "CarbsGrams")]
    [InlineData("FoodProducts", "CarbsPer100Grams")]
    public async Task MigratedNutritionColumns_HaveTwoDecimalPlaces(string table, string column)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var scale = await db.Database.SqlQuery<int>($"""
            SELECT numeric_scale AS "Value"
            FROM information_schema.columns
            WHERE table_schema = 'public' AND table_name = {table} AND column_name = {column}
            """).SingleAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, scale);
    }

    [Fact]
    public async Task MixedMeal_PreservesValuesAndSnapshots()
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var meal = CreateMeal();
        var productItem = CreateProductItem(meal);
        var manualItem = CreateManualItem(meal, 3.21m);
        productItem.WeightGrams = 123.45m;
        productItem.CarbsGrams = 15.23m;
        meal.CarbsGrams = 18.44m;
        db.MealItems.AddRange(productItem, manualItem);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        var saved = await db.Meals.Include(m => m.Items).SingleAsync(m => m.Id == meal.Id, ct);
        Assert.Equal(18.44m, saved.CarbsGrams);
        Assert.Equal(12m, saved.CarbsGramsPerBreadUnit);
        Assert.Equal(meal.DateTime, saved.DateTime);
        Assert.Equal(2, saved.Items.Count);
        Assert.Equal(saved.CarbsGrams, saved.Items.Sum(i => i.CarbsGrams));

        var product = Assert.Single(saved.Items, i => i.Kind == MealItemKind.Product);
        Assert.Equal(productItem.Id, product.Id);
        Assert.Equal(productItem.FoodProductId, product.FoodProductId);
        Assert.Equal("Снимок продукта", product.NameSnapshot);
        Assert.Equal(SnapshotTime, product.SnapshotCreatedAt);
        Assert.Equal(DateTimeKind.Utc, product.SnapshotCreatedAt!.Value.Kind);
        Assert.Equal(123.45m, product.WeightGrams);
        Assert.Equal(12.34m, product.CarbsPer100GramsSnapshot);
        Assert.Equal(15.23m, product.CarbsGrams);
        Assert.Equal(1, product.CalculationVersion);

        var manual = Assert.Single(saved.Items, i => i.Kind == MealItemKind.ManualCarbs);
        Assert.Equal(3.21m, manual.CarbsGrams);
        Assert.Null(manual.FoodProductId);
        Assert.Null(manual.WeightGrams);
        Assert.Null(manual.CarbsPer100GramsSnapshot);
        Assert.Null(manual.SnapshotCreatedAt);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    public async Task ManualCarbs_AllowsBoundaryValues(int carbs)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var meal = CreateMeal();
        meal.CarbsGrams = carbs;
        var item = CreateManualItem(meal, carbs);
        db.MealItems.Add(item);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        var saved = await db.MealItems.SingleAsync(i => i.Id == item.Id, ct);
        Assert.Equal((decimal)carbs, saved.CarbsGrams);
    }

    [Theory]
    [InlineData("0.01", "0")]
    [InlineData("0.01", "100")]
    [InlineData("5000", "0")]
    [InlineData("1000", "100")]
    public async Task Product_AllowsBoundaryValues(string weight, string carbsPer100)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var meal = CreateMeal();
        var item = CreateProductItem(meal);
        item.WeightGrams = decimal.Parse(weight, CultureInfo.InvariantCulture);
        item.CarbsPer100GramsSnapshot = decimal.Parse(carbsPer100, CultureInfo.InvariantCulture);
        item.CarbsGrams = decimal.Round(item.WeightGrams.Value * item.CarbsPer100GramsSnapshot.Value / 100m, 2, MidpointRounding.AwayFromZero);

        meal.CarbsGrams = item.CarbsGrams;
        db.MealItems.Add(item);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        var saved = await db.MealItems.SingleAsync(i => i.Id == item.Id, ct);

        Assert.Equal(item.WeightGrams, saved.WeightGrams);
        Assert.Equal(item.CarbsPer100GramsSnapshot, saved.CarbsPer100GramsSnapshot);
        Assert.Equal(item.CarbsGrams, saved.CarbsGrams);
    }

    [Theory]
    [InlineData("product-without-source")]
    [InlineData("product-without-snapshot-time")]
    [InlineData("product-without-weight")]
    [InlineData("product-with-zero-weight")]
    [InlineData("product-with-negative-weight")]
    [InlineData("product-with-excess-weight")]
    [InlineData("product-without-nutrition")]
    [InlineData("product-with-negative-nutrition")]
    [InlineData("product-with-excess-nutrition")]
    [InlineData("manual-with-source")]
    [InlineData("manual-with-weight")]
    [InlineData("manual-with-nutrition")]
    [InlineData("manual-with-snapshot-time")]
    [InlineData("recipe")]
    [InlineData("unknown-kind")]
    public async Task InvalidKindFields_AreRejected(string scenario)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var meal = CreateMeal();
        var item = CreateProductItem(meal);
        var sourceId = item.FoodProductId;
        // Сначала сохраняем допустимые источники, чтобы проверять именно CHECK, а не FK.
        db.Meals.Add(meal);
        db.FoodProducts.Add(item.FoodProduct!);
        await db.SaveChangesAsync(ct);

        if (scenario.StartsWith("manual", StringComparison.Ordinal))
            item = CreateManualItem(meal);

        switch (scenario)
        {
            case "product-without-source": item.FoodProduct = null; item.FoodProductId = null; break;
            case "product-without-snapshot-time": item.SnapshotCreatedAt = null; break;
            case "product-without-weight": item.WeightGrams = null; break;
            case "product-with-zero-weight": item.WeightGrams = 0m; break;
            case "product-with-negative-weight": item.WeightGrams = -0.01m; break;
            case "product-with-excess-weight": item.WeightGrams = 5000.01m; break;
            case "product-without-nutrition": item.CarbsPer100GramsSnapshot = null; break;
            case "product-with-negative-nutrition": item.CarbsPer100GramsSnapshot = -0.01m; break;
            case "product-with-excess-nutrition": item.CarbsPer100GramsSnapshot = 100.01m; break;
            case "manual-with-source": item.FoodProductId = sourceId; break;
            case "manual-with-weight": item.WeightGrams = 1m; break;
            case "manual-with-nutrition": item.CarbsPer100GramsSnapshot = 0m; break;
            case "manual-with-snapshot-time": item.SnapshotCreatedAt = SnapshotTime; break;
            case "recipe": item.Kind = MealItemKind.RecipePortion; break;
            case "unknown-kind": item.Kind = (MealItemKind)999; break;
            default: throw new ArgumentOutOfRangeException(nameof(scenario));
        }

        db.MealItems.Add(item);
        await AssertSaveFailsAsync(db, PostgresErrorCodes.CheckViolation, "CK_MealItems_KindFields");
    }

    [Theory]
    [InlineData("negative-carbs", "CK_MealItems_CarbsGrams_Range")]
    [InlineData("excess-carbs", "CK_MealItems_CarbsGrams_Range")]
    [InlineData("zero-version", "CK_MealItems_CalculationVersion")]
    [InlineData("future-version", "CK_MealItems_CalculationVersion")]
    [InlineData("empty-name", "CK_MealItems_NameSnapshot_NotBlank")]
    [InlineData("blank-name", "CK_MealItems_NameSnapshot_NotBlank")]
    public async Task InvalidItemValues_AreRejected(string scenario, string constraint)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var item = CreateManualItem(CreateMeal());

        switch (scenario)
        {
            case "negative-carbs": item.CarbsGrams = -0.01m; break;
            case "excess-carbs": item.CarbsGrams = 1000.01m; break;
            case "zero-version": item.CalculationVersion = 0; break;
            case "future-version": item.CalculationVersion = 2; break;
            case "empty-name": item.NameSnapshot = ""; break;
            case "blank-name": item.NameSnapshot = "   "; break;
        }
        db.MealItems.Add(item);
        await AssertSaveFailsAsync(db, PostgresErrorCodes.CheckViolation, constraint);
    }

    [Theory]
    [InlineData("negative-carbs", "CK_Meals_CarbsGrams_Range")]
    [InlineData("excess-carbs", "CK_Meals_CarbsGrams_Range")]
    [InlineData("zero-coefficient", "CK_Meals_CarbsGramsPerBreadUnit")]
    [InlineData("other-coefficient", "CK_Meals_CarbsGramsPerBreadUnit")]
    public async Task InvalidMealValues_AreRejected(string scenario, string constraint)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var meal = CreateMeal();

        switch (scenario)
        {
            case "negative-carbs": meal.CarbsGrams = -0.01m; break;
            case "excess-carbs": meal.CarbsGrams = 1000.01m; break;
            case "zero-coefficient": meal.CarbsGramsPerBreadUnit = 0m; break;
            case "other-coefficient": meal.CarbsGramsPerBreadUnit = 10m; break;
        }
        db.Meals.Add(meal);
        await AssertSaveFailsAsync(db, PostgresErrorCodes.CheckViolation, constraint);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnknownForeignKey_IsRejected(bool unknownMeal)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var meal = CreateMeal();
        db.Meals.Add(meal);
        await db.SaveChangesAsync(ct);
        var item = CreateProductItem(meal);

        if (unknownMeal)
        {
            item.Meal = null!;
            item.MealId = Guid.NewGuid();
        }
        else
        {
            item.FoodProduct = null;
            item.FoodProductId = Guid.NewGuid();
        }

        db.MealItems.Add(item);
        await AssertSaveFailsAsync(db, PostgresErrorCodes.ForeignKeyViolation,
            unknownMeal ? "FK_MealItems_Meals_MealId" : "FK_MealItems_FoodProducts_FoodProductId");
    }

    [Fact]
    public async Task UsedProduct_CannotBeDeleted_AndRecordsRemain()
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var item = CreateProductItem(CreateMeal());
        db.MealItems.Add(item);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        // Прямое удаление проверяет ограничение PostgreSQL без помощи отслеживания EF.
        var exception = await Assert.ThrowsAsync<PostgresException>(async () =>
            await db.FoodProducts.Where(p => p.Id == item.FoodProductId).ExecuteDeleteAsync(ct));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, exception.SqlState);
        Assert.Equal("FK_MealItems_FoodProducts_FoodProductId", exception.ConstraintName);
        Assert.True(await db.FoodProducts.AnyAsync(p => p.Id == item.FoodProductId, ct));
        Assert.True(await db.MealItems.AnyAsync(i => i.Id == item.Id, ct));
        Assert.True(await db.Meals.AnyAsync(m => m.Id == item.MealId, ct));
    }

    [Fact]
    public async Task DeleteMeal_DeletesItems_PreservesProductMeasurementAndDose()
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var meal = CreateMeal();
        var productItem = CreateProductItem(meal);
        var manualItem = CreateManualItem(meal, 0m);
        var measurement = new GlucoseMeasurement
        {
            Meal = meal,
            UserId = meal.UserId,
            DateTime = meal.DateTime,
            Value = 5.5m
        };
        var dose = new InsulinDose
        {
            Meal = meal,
            UserId = meal.UserId,
            DateTime = meal.DateTime,
            Units = 1m,
            InsulinType = new InsulinType { Name = $"Тестовый инсулин {Guid.NewGuid():N}" }
        };
        db.MealItems.AddRange(productItem, manualItem);
        db.GlucoseMeasurements.Add(measurement);
        db.InsulinDoses.Add(dose);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        Assert.Equal(1, await db.Meals.Where(m => m.Id == meal.Id).ExecuteDeleteAsync(ct));
        Assert.False(await db.MealItems.AnyAsync(i => i.MealId == meal.Id, ct));
        Assert.True(await db.FoodProducts.AnyAsync(p => p.Id == productItem.FoodProductId, ct));
        Assert.Null((await db.GlucoseMeasurements.SingleAsync(g => g.Id == measurement.Id, ct)).MealId);
        Assert.Null((await db.InsulinDoses.SingleAsync(d => d.Id == dose.Id, ct)).MealId);
    }

    [Fact]
    public async Task CatalogEditAndArchive_DoNotChangeSavedSnapshot()
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var item = CreateProductItem(CreateMeal());
        db.MealItems.Add(item);
        await db.SaveChangesAsync(ct);
        var source = item.FoodProduct!;
        source.Name = "Исправленное название";
        source.CarbsPer100Grams = 99.99m;
        source.IsArchived = true;
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        var saved = await db.MealItems.Include(i => i.FoodProduct).SingleAsync(i => i.Id == item.Id, ct);

        Assert.Equal("Снимок продукта", saved.NameSnapshot);
        Assert.Equal(12.34m, saved.CarbsPer100GramsSnapshot);
        Assert.Equal(12.34m, saved.CarbsGrams);
        Assert.Equal(SnapshotTime, saved.SnapshotCreatedAt);
        Assert.Equal(1, saved.CalculationVersion);
        Assert.True(saved.FoodProduct!.IsArchived);
        Assert.Equal(99.99m, saved.FoodProduct.CarbsPer100Grams);
    }

    [Fact]
    public async Task InvalidItem_RollsBackEntireSave()
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var meal = CreateMeal();
        var valid = CreateProductItem(meal);
        var invalid = CreateManualItem(meal);
        invalid.WeightGrams = 1m;
        db.MealItems.AddRange(valid, invalid);
        await AssertSaveFailsAsync(db, PostgresErrorCodes.CheckViolation, "CK_MealItems_KindFields");
        db.ChangeTracker.Clear();

        Assert.False(await db.Meals.AnyAsync(m => m.Id == meal.Id, ct));
        Assert.False(await db.MealItems.AnyAsync(i => i.Id == valid.Id || i.Id == invalid.Id, ct));
        Assert.False(await db.FoodProducts.AnyAsync(p => p.Id == valid.FoodProductId, ct));
    }

    private static Meal CreateMeal() => new()
    {
        Id = Guid.NewGuid(),
        UserId = Guid.NewGuid(),
        DateTime = SnapshotTime,
        MealType = MealType.Lunch,
        CarbsGrams = 12.34m
    };

    private static MealItem CreateManualItem(Meal meal, decimal carbs = 12.34m) => new()
    {
        Id = Guid.NewGuid(),
        Meal = meal,
        MealId = meal.Id,
        Kind = MealItemKind.ManualCarbs,
        NameSnapshot = "Ручные углеводы",
        CarbsGrams = carbs,
        CalculationVersion = 1
    };

    private static MealItem CreateProductItem(Meal meal)
    {
        var source = new FoodProduct
        {
            Id = Guid.NewGuid(),
            Name = "Снимок продукта",
            CarbsPer100Grams = 12.34m
        };
        return new MealItem
        {
            Id = Guid.NewGuid(),
            Meal = meal,
            MealId = meal.Id,
            Kind = MealItemKind.Product,
            FoodProduct = source,
            FoodProductId = source.Id,
            NameSnapshot = source.Name,
            SnapshotCreatedAt = SnapshotTime,
            WeightGrams = 100m,
            CarbsPer100GramsSnapshot = source.CarbsPer100Grams,
            CarbsGrams = 12.34m,
            CalculationVersion = 1
        };
    }

    private static async Task AssertSaveFailsAsync(ApplicationDbContext db, string sqlState, string constraint)
    {
        var exception = await Assert.ThrowsAsync<DbUpdateException>(async () =>
            await db.SaveChangesAsync(TestContext.Current.CancellationToken));
        var postgres = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(sqlState, postgres.SqlState);
        Assert.Equal(constraint, postgres.ConstraintName);
    }
}
