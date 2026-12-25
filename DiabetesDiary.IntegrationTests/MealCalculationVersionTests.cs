using System.ComponentModel.DataAnnotations;
using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Enums;
using DiabetesDiary.Domain.Interfaces;
using DiabetesDiary.Dtos.Meals;
using DiabetesDiary.Services;
using Moq;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class MealCalculationVersionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Read_UnknownCalculationVersion_ReturnsSavedResult(bool recipe)
    {
        var ct = TestContext.Current.CancellationToken;
        var meal = SavedMeal(recipe);
        var repository = new Mock<IMealRepository>(MockBehavior.Strict);
        repository.Setup(r => r.GetByIdForUserAsync(meal.Id, meal.UserId, ct)).ReturnsAsync(meal);
        var service = Service(repository.Object);

        var response = await service.GetByIdAsync(meal.Id, meal.UserId, ct);

        Assert.NotNull(response);
        Assert.Equal(24m, response.CarbsGrams);
        Assert.Equal(12m, response.CarbsGramsPerBreadUnit);
        Assert.Equal(2m, response.BreadUnits);
        var item = Assert.Single(response.Items);
        Assert.Equal(42, item.CalculationVersion);
        Assert.Equal(24m, item.CarbsGrams);
        repository.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateDescription_UnknownCalculationVersion_PreservesResultAndCoefficient(bool recipe)
    {
        var ct = TestContext.Current.CancellationToken;
        var meal = SavedMeal(recipe);
        var item = Assert.Single(meal.Items);
        var repository = new Mock<IMealRepository>(MockBehavior.Strict);
        repository.Setup(r => r.GetOwnedByIdAsync(meal.Id, meal.UserId, ct)).ReturnsAsync(meal);
        repository.Setup(r => r.SaveChangesAsync(ct)).ReturnsAsync(1);
        var request = Request(meal, item, recipe, 100m);

        var response = await Service(repository.Object).UpdateAsync(meal.Id, meal.UserId, request, ct);

        Assert.NotNull(response);
        Assert.Equal("Новое описание", response.Description);
        Assert.Equal(24m, response.CarbsGrams);
        Assert.Equal(12m, response.CarbsGramsPerBreadUnit);
        Assert.Equal(2m, response.BreadUnits);
        Assert.Equal(42, Assert.Single(response.Items).CalculationVersion);
        Assert.Equal(24m, item.CarbsGrams);
        repository.Verify(r => r.SaveChangesAsync(ct), Times.Once);
    }

    [Theory]
    [InlineData(false, false, "items[0].weightGrams")]
    [InlineData(true, false, "items[0].weightGrams")]
    [InlineData(true, true, "items[0].finishedWeightGrams")]
    public async Task UpdateNumbers_UnknownCalculationVersion_RejectsWithoutApplyingChanges(
        bool recipe, bool changeOutput, string field)
    {
        var ct = TestContext.Current.CancellationToken;
        var meal = SavedMeal(recipe);
        var item = Assert.Single(meal.Items);
        var repository = new Mock<IMealRepository>(MockBehavior.Strict);
        repository.Setup(r => r.GetOwnedByIdAsync(meal.Id, meal.UserId, ct)).ReturnsAsync(meal);
        var request = changeOutput
            ? new UpdateMealRequest(meal.DateTime, meal.MealType,
                new[] { new UpdateRecipePortionMealItemRequest(item.RecipeId!.Value, 100m, item.Id) { FinishedWeightGrams = 300m } }, "Новое описание")
            : Request(meal, item, recipe, 200m);

        var error = await Assert.ThrowsAsync<ValidationException>(
            () => Service(repository.Object).UpdateAsync(meal.Id, meal.UserId, request, ct));

        Assert.Contains(field, error.ValidationResult.MemberNames);
        Assert.Equal("Исходное описание", meal.Description);
        Assert.Equal(24m, meal.CarbsGrams);
        Assert.Equal(12m, meal.CarbsGramsPerBreadUnit);
        Assert.Equal(100m, item.WeightGrams);
        Assert.Equal(24m, item.CarbsGrams);
        Assert.Equal(42, item.CalculationVersion);
        if (recipe)
            Assert.Equal(600m, item.FinishedWeightGramsSnapshot);
        repository.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private static MealService Service(IMealRepository repository) => new(repository,
        new Mock<IFoodProductRepository>(MockBehavior.Strict).Object,
        new Mock<IRecipeRepository>(MockBehavior.Strict).Object);

    private static UpdateMealRequest Request(Meal meal, MealItem item, bool recipe, decimal weight)
    {
        UpdateMealItemRequest row = recipe
            ? new UpdateRecipePortionMealItemRequest(item.RecipeId!.Value, weight, item.Id)
            : new UpdateProductMealItemRequest(item.FoodProductId!.Value, weight, item.Id);
        return new UpdateMealRequest(meal.DateTime, meal.MealType, new[] { row }, "Новое описание");
    }

    private static Meal SavedMeal(bool recipe)
    {
        var meal = new Meal
        {
            Id = Guid.NewGuid(), UserId = Guid.NewGuid(),
            DateTime = new DateTime(2026, 11, 1, 12, 30, 0, DateTimeKind.Utc),
            MealType = MealType.Lunch, Description = "Исходное описание",
            CarbsGrams = 24m, CarbsGramsPerBreadUnit = 12m
        };
        // Синтетическая неизвестная версия: не добавляем в приложение новый алгоритм.
        meal.Items.Add(new MealItem
        {
            Id = Guid.NewGuid(), MealId = meal.Id,
            Kind = recipe ? MealItemKind.RecipePortion : MealItemKind.Product,
            RecipeId = recipe ? Guid.NewGuid() : null,
            FoodProductId = recipe ? null : Guid.NewGuid(),
            NameSnapshot = "Сохранённая строка", SnapshotCreatedAt = meal.DateTime,
            WeightGrams = 100m, CarbsPer100GramsSnapshot = recipe ? null : 20m,
            FinishedWeightGramsSnapshot = recipe ? 600m : null,
            CarbsGrams = 24m, CalculationVersion = 42
        });
        return meal;
    }
}
