using System.ComponentModel.DataAnnotations;
using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Enums;
using DiabetesDiary.Domain.Interfaces;
using DiabetesDiary.Dtos.Meals;
using DiabetesDiary.Services;
using Moq;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class MealServiceTests
{
    [Fact]
    public async Task Create_MixedMeal_SavesCompositionAndSnapshots()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = Guid.NewGuid();

        var product = new FoodProduct
        {
            Id = Guid.NewGuid(),
            Name = "Тестовый продукт",
            CarbsPer100Grams = 20m
        };

        var meals = new Mock<IMealRepository>(MockBehavior.Strict);
        var products = new Mock<IFoodProductRepository>(MockBehavior.Strict);

        products.Setup(r => r.GetAvailableByIdAsync(product.Id, userId, ct)).ReturnsAsync(product);

        Meal? saved = null;

        meals.Setup(r => r.AddAsync(It.IsAny<Meal>(), ct)).Callback<Meal, CancellationToken>((meal, _) => saved = meal)
                          .Returns(Task.CompletedTask);

        meals.Setup(r => r.SaveChangesAsync(ct)).ReturnsAsync(3);

        var request = Request(new CreateProductMealItemRequest(product.Id, 150m), new CreateManualCarbsMealItemRequest("  Ручная строка  ", 6m));

        var before = DateTime.UtcNow;
        var service = new MealService(meals.Object, products.Object, new Mock<IRecipeRepository>(MockBehavior.Strict).Object);

        var result = await service.CreateAsync(userId, request, ct);

        var after = DateTime.UtcNow;

        Assert.NotNull(saved);
        Assert.NotEqual(Guid.Empty, result.Id);
        Assert.Equal(result.Id, saved.Id);
        Assert.Equal(userId, saved.UserId);
        Assert.Equal(2, saved.Items.Count);
        Assert.Equal(36m, saved.CarbsGrams);
        Assert.Equal(saved.Items.Sum(i => i.CarbsGrams), saved.CarbsGrams);

        Assert.Equal(36m, result.CarbsGrams);
        Assert.Equal(12m, result.CarbsGramsPerBreadUnit);
        Assert.Equal(3m, result.BreadUnits);
        Assert.Equal(MealType.Lunch, result.MealType);
        Assert.Equal("Обед", result.Description);
        Assert.Equal(new DateTime(2026, 11, 3, 12, 30, 0, DateTimeKind.Utc), result.DateTime);

        var productItem = Assert.Single(result.Items, i => i.Kind == MealItemKind.Product);

        Assert.Equal((Guid?)product.Id, productItem.FoodProductId);
        Assert.Equal("Тестовый продукт", productItem.NameSnapshot);
        Assert.Equal((decimal?)150m, productItem.WeightGrams);
        Assert.Equal((decimal?)20m, productItem.CarbsPer100GramsSnapshot);
        Assert.Equal(30m, productItem.CarbsGrams);

        Assert.True(productItem.SnapshotCreatedAt.HasValue);
        var snapshotTime = productItem.SnapshotCreatedAt.Value;

        Assert.Equal(DateTimeKind.Utc, snapshotTime.Kind);
        Assert.Equal(0L, snapshotTime.Ticks % TimeSpan.TicksPerMinute);
        Assert.InRange(snapshotTime, before.AddTicks(-(before.Ticks % TimeSpan.TicksPerMinute)), after);

        var manualItem = Assert.Single(result.Items, i => i.Kind == MealItemKind.ManualCarbs);

        Assert.Equal("Ручная строка", manualItem.NameSnapshot);
        Assert.Equal(6m, manualItem.CarbsGrams);
        Assert.Null(manualItem.FoodProductId);
        Assert.Null(manualItem.SnapshotCreatedAt);
        Assert.Null(manualItem.WeightGrams);
        Assert.Null(manualItem.CarbsPer100GramsSnapshot);

        Assert.All(saved.Items, item =>
        {
            Assert.NotEqual(Guid.Empty, item.Id);
            Assert.Equal(saved.Id, item.MealId);
            Assert.Equal(1, item.CalculationVersion);

            var responseItem = Assert.Single(result.Items, i => i.Id == item.Id);

            Assert.Equal(item.NameSnapshot, responseItem.NameSnapshot);
            Assert.Equal(item.CarbsGrams, responseItem.CarbsGrams);
            Assert.Equal(item.SnapshotCreatedAt, responseItem.SnapshotCreatedAt);
        });

        Assert.Equal(2, result.Items.Select(i => i.Id).Distinct().Count());

        // Изменение исходного объекта не должно менять снимок.
        product.Name = "Исправленное название";
        product.CarbsPer100Grams = 99m;

        var savedProduct = Assert.Single(saved.Items, i => i.Kind == MealItemKind.Product);

        Assert.Equal("Тестовый продукт", savedProduct.NameSnapshot);
        Assert.Equal((decimal?)20m, savedProduct.CarbsPer100GramsSnapshot);
        Assert.Equal(30m, savedProduct.CarbsGrams);

        meals.Verify(r => r.AddAsync(It.IsAny<Meal>(), ct), Times.Once);
        meals.Verify(r => r.SaveChangesAsync(ct), Times.Once);
        products.Verify(r => r.GetAvailableByIdAsync(product.Id, userId, ct), Times.Once);

        meals.VerifyNoOtherCalls();
        products.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Create_UnavailableOrArchivedProduct_DoesNotSave(bool archived)
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = Guid.NewGuid();
        var productId = Guid.NewGuid();

        var meals = new Mock<IMealRepository>(MockBehavior.Strict);
        var products = new Mock<IFoodProductRepository>(MockBehavior.Strict);

        FoodProduct? product = archived
            ? new FoodProduct
            {
                Id = productId,
                Name = "Архивный продукт",
                CarbsPer100Grams = 10m,
                IsArchived = true
            }
            : null;

        products.Setup(r => r.GetAvailableByIdAsync(productId, userId, ct)).ReturnsAsync(product);

        var service = new MealService(meals.Object, products.Object, new Mock<IRecipeRepository>(MockBehavior.Strict).Object);

        // Первая строка корректна, ошибка возникает на второй.
        var request = Request(new CreateManualCarbsMealItemRequest("Ручная строка", 5m), new CreateProductMealItemRequest(productId, 100m));

        var exception = await Assert.ThrowsAsync<ValidationException>(() => service.CreateAsync(userId, request, ct));

        Assert.Contains("items[1].foodProductId", exception.ValidationResult.MemberNames);

        products.Verify(r => r.GetAvailableByIdAsync(productId, userId, ct), Times.Once);

        meals.VerifyNoOtherCalls();
        products.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Create_TotalAboveLimit_DoesNotSave()
    {
        var ct = TestContext.Current.CancellationToken;
        var meals = new Mock<IMealRepository>(MockBehavior.Strict);
        var products = new Mock<IFoodProductRepository>(MockBehavior.Strict);
        var service = new MealService(meals.Object, products.Object, new Mock<IRecipeRepository>(MockBehavior.Strict).Object);

        var request = Request(new CreateManualCarbsMealItemRequest("Первая строка", 600m), new CreateManualCarbsMealItemRequest("Вторая строка", 500m));

        var exception = await Assert.ThrowsAsync<ValidationException>(() => service.CreateAsync(Guid.NewGuid(), request, ct));

        Assert.Contains("items", exception.ValidationResult.MemberNames);
        meals.VerifyNoOtherCalls();
        products.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Create_ProductCarbsAboveLimit_ReportsItemField()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = Guid.NewGuid();

        var product = new FoodProduct
        {
            Id = Guid.NewGuid(),
            Name = "Тестовый продукт",
            CarbsPer100Grams = 100m
        };

        var meals = new Mock<IMealRepository>(MockBehavior.Strict);
        var products = new Mock<IFoodProductRepository>(MockBehavior.Strict);

        products.Setup(r => r.GetAvailableByIdAsync(product.Id, userId, ct)).ReturnsAsync(product);

        var service = new MealService(meals.Object, products.Object, new Mock<IRecipeRepository>(MockBehavior.Strict).Object);
        var request = Request(new CreateProductMealItemRequest(product.Id, 1001m));

        var exception = await Assert.ThrowsAsync<ValidationException>(() => service.CreateAsync(userId, request, ct));

        Assert.Contains("items[0].carbsGrams", exception.ValidationResult.MemberNames);

        products.Verify(r => r.GetAvailableByIdAsync(product.Id, userId, ct), Times.Once);

        meals.VerifyNoOtherCalls();
        products.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Create_InvalidRequest_DoesNotAccessRepositories()
    {
        var ct = TestContext.Current.CancellationToken;
        var meals = new Mock<IMealRepository>(MockBehavior.Strict);
        var products = new Mock<IFoodProductRepository>(MockBehavior.Strict);
        var service = new MealService(meals.Object, products.Object, new Mock<IRecipeRepository>(MockBehavior.Strict).Object);

        var request = Request(new CreateManualCarbsMealItemRequest("   ", 5m));

        var exception = await Assert.ThrowsAsync<ValidationException>(() => service.CreateAsync(Guid.NewGuid(), request, ct));

        Assert.Contains("items[0].name", exception.ValidationResult.MemberNames);
        meals.VerifyNoOtherCalls();
        products.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetAll_ReturnsPageAndNormalizesFilters(bool withFilters)
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = Guid.NewGuid();
        var meal = SavedMeal(userId);

        var meals = new Mock<IMealRepository>(MockBehavior.Strict);
        var products = new Mock<IFoodProductRepository>(MockBehavior.Strict);

        // После отбрасывания секунд обе границы совпадают.
        DateTime? from = withFilters ? new DateTime(2026, 11, 3, 12, 30, 50, DateTimeKind.Utc) : null;

        DateTime? to = withFilters ? new DateTime(2026, 11, 3, 12, 30, 10, DateTimeKind.Utc) : null;

        DateTime? expectedBoundary = withFilters ? meal.DateTime : null;
        IReadOnlyList<Meal> page = new[] { meal };

        meals.Setup(r => r.GetByUserIdAsync(userId, expectedBoundary, expectedBoundary, 5, 10, ct))
                          .ReturnsAsync((Items: page, TotalCount: 37));

        var service = new MealService(meals.Object, products.Object, new Mock<IRecipeRepository>(MockBehavior.Strict).Object);

        var result = await service.GetAllAsync(userId, from, to, 5, 10, ct);

        Assert.Equal(37, result.TotalCount);
        Assert.Equal(5, result.Skip);
        Assert.Equal(10, result.Take);

        var response = Assert.Single(result.Items);
        AssertMealResponse(meal, response);

        meals.Verify(r => r.GetByUserIdAsync(userId, expectedBoundary, expectedBoundary, 5, 10, ct), Times.Once);

        meals.VerifyNoOtherCalls();
        products.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(-1, 20, "skip")]
    [InlineData(0, 0, "take")]
    [InlineData(0, 101, "take")]
    public async Task GetAll_InvalidPagination_DoesNotAccessRepositories(int skip, int take, string expectedField)
    {
        var ct = TestContext.Current.CancellationToken;
        var meals = new Mock<IMealRepository>(MockBehavior.Strict);
        var products = new Mock<IFoodProductRepository>(MockBehavior.Strict);
        var service = new MealService(meals.Object, products.Object, new Mock<IRecipeRepository>(MockBehavior.Strict).Object);

        var exception = await Assert.ThrowsAsync<ValidationException>(
            () => service.GetAllAsync(
                Guid.NewGuid(),
                skip: skip,
                take: take,
                cancellationToken: ct));

        Assert.Contains(expectedField, exception.ValidationResult.MemberNames);
        meals.VerifyNoOtherCalls();
        products.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(true, DateTimeKind.Unspecified)]
    [InlineData(true, DateTimeKind.Local)]
    [InlineData(true, DateTimeKind.Utc)]
    [InlineData(false, DateTimeKind.Unspecified)]
    [InlineData(false, DateTimeKind.Local)]
    [InlineData(false, DateTimeKind.Utc)]
    public async Task GetAll_InvalidDate_DoesNotAccessRepositories(bool isFrom, DateTimeKind kind)
    {
        var ct = TestContext.Current.CancellationToken;
        var meals = new Mock<IMealRepository>(MockBehavior.Strict);
        var products = new Mock<IFoodProductRepository>(MockBehavior.Strict);
        var service = new MealService(meals.Object, products.Object, new Mock<IRecipeRepository>(MockBehavior.Strict).Object);

        // Для UTC проверяем запрет минимальной даты;
        // для остальных Kind — запрет времени без нормализации в UTC.
        var date = kind == DateTimeKind.Utc ? DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc)
                           : new DateTime(2026, 11, 3, 12, 30, 0, kind);

        var exception = await Assert.ThrowsAsync<ValidationException>(() => service.GetAllAsync(
                Guid.NewGuid(),
                from: isFrom ? date : null,
                to: isFrom ? null : date,
                cancellationToken: ct));

        Assert.Contains(isFrom ? "from" : "to", exception.ValidationResult.MemberNames);

        meals.VerifyNoOtherCalls();
        products.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GetAll_ReversedPeriod_DoesNotAccessRepositories()
    {
        var ct = TestContext.Current.CancellationToken;
        var meals = new Mock<IMealRepository>(MockBehavior.Strict);
        var products = new Mock<IFoodProductRepository>(MockBehavior.Strict);
        var service = new MealService(meals.Object, products.Object, new Mock<IRecipeRepository>(MockBehavior.Strict).Object);

        var from = new DateTime(2026, 11, 3, 12, 31, 0, DateTimeKind.Utc);
        var to = from.AddMinutes(-1);

        var exception = await Assert.ThrowsAsync<ValidationException>(() => service.GetAllAsync(Guid.NewGuid(), from, to, cancellationToken: ct));

        Assert.Contains("from", exception.ValidationResult.MemberNames);
        meals.VerifyNoOtherCalls();
        products.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetById_ReturnsMealOrNull(bool found)
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = Guid.NewGuid();
        var meal = SavedMeal(userId);

        var meals = new Mock<IMealRepository>(MockBehavior.Strict);
        var products = new Mock<IFoodProductRepository>(MockBehavior.Strict);

        meals.Setup(r => r.GetByIdForUserAsync(meal.Id, userId, ct)).ReturnsAsync(found ? meal : null);

        var service = new MealService(meals.Object, products.Object, new Mock<IRecipeRepository>(MockBehavior.Strict).Object);

        var result = await service.GetByIdAsync(meal.Id, userId, ct);

        if (found)
        {
            Assert.NotNull(result);
            AssertMealResponse(meal, result);
        }
        else
        {
            Assert.Null(result);
        }

        meals.Verify(r => r.GetByIdForUserAsync(meal.Id, userId, ct), Times.Once);

        meals.VerifyNoOtherCalls();
        products.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Delete_SavesOnlyWhenOwnedMealExists(bool found)
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = Guid.NewGuid();
        var meal = SavedMeal(userId);

        var meals = new Mock<IMealRepository>(MockBehavior.Strict);
        var products = new Mock<IFoodProductRepository>(MockBehavior.Strict);

        meals.Setup(r => r.GetOwnedByIdAsync(meal.Id, userId, ct)).ReturnsAsync(found ? meal : null);

        if (found)
        {
            var sequence = new MockSequence();

            meals.InSequence(sequence).Setup(r => r.Delete(meal));

            meals.InSequence(sequence).Setup(r => r.SaveChangesAsync(ct)).ReturnsAsync(2);
        }

        var service = new MealService(meals.Object, products.Object, new Mock<IRecipeRepository>(MockBehavior.Strict).Object);

        var result = await service.DeleteAsync(meal.Id, userId, ct);

        Assert.Equal(found, result);

        meals.Verify(r => r.GetOwnedByIdAsync(meal.Id, userId, ct), Times.Once);

        meals.Verify(r => r.Delete(meal), found ? Times.Once() : Times.Never());

        meals.Verify(r => r.SaveChangesAsync(ct), found ? Times.Once() : Times.Never());

        meals.VerifyNoOtherCalls();
        products.VerifyNoOtherCalls();
    }

    private static Meal SavedMeal(Guid userId)
    {
        var meal = new Meal
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            DateTime = new DateTime(
                2026, 11, 3, 12, 30, 0, DateTimeKind.Utc),
            MealType = MealType.Lunch,
            Description = "Тестовый обед",
            CarbsGrams = 24m,
            CarbsGramsPerBreadUnit = 12m
        };

        meal.Items.Add(new MealItem
        {
            Id = Guid.NewGuid(),
            MealId = meal.Id,
            Kind = MealItemKind.ManualCarbs,
            NameSnapshot = "Ручные углеводы",
            CarbsGrams = 24m,
            CalculationVersion = 1
        });

        return meal;
    }

    private static void AssertMealResponse(Meal expected, MealResponse actual)
    {
        Assert.Equal(expected.Id, actual.Id);
        Assert.Equal(expected.DateTime, actual.DateTime);
        Assert.Equal(expected.MealType, actual.MealType);
        Assert.Equal(expected.Description, actual.Description);
        Assert.Equal(24m, actual.CarbsGrams);
        Assert.Equal(12m, actual.CarbsGramsPerBreadUnit);
        Assert.Equal(2m, actual.BreadUnits);

        var expectedItem = Assert.Single(expected.Items);
        var actualItem = Assert.Single(actual.Items);

        Assert.Equal(expectedItem.Id, actualItem.Id);
        Assert.Equal(MealItemKind.ManualCarbs, actualItem.Kind);
        Assert.Equal("Ручные углеводы", actualItem.NameSnapshot);
        Assert.Equal(24m, actualItem.CarbsGrams);
        Assert.Equal(1, actualItem.CalculationVersion);
        Assert.Null(actualItem.FoodProductId);
        Assert.Null(actualItem.SnapshotCreatedAt);
        Assert.Null(actualItem.WeightGrams);
        Assert.Null(actualItem.CarbsPer100GramsSnapshot);
    }

    private static CreateMealRequest Request(params CreateMealItemRequest[] items)
    {
        return new CreateMealRequest(new DateTime(2026, 11, 3, 12, 30, 45, DateTimeKind.Utc), MealType.Lunch, items, "  Обед  ");
    }
}