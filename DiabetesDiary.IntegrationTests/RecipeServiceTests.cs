using System.ComponentModel.DataAnnotations;
using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Interfaces;
using DiabetesDiary.Dtos.Recipes;
using DiabetesDiary.Services;
using Moq;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class RecipeServiceTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetAll_ForwardsOwnerArchiveAndPagination_AndMapsSnapshots(bool includeArchived)
    {
        var ct = TestContext.Current.CancellationToken;
        var recipe = SavedRecipe();
        recipe.IsArchived = includeArchived;
        var recipes = new Mock<IRecipeRepository>(MockBehavior.Strict);
        var products = new Mock<IFoodProductRepository>(MockBehavior.Strict);
        recipes.Setup(r => r.GetByUserIdAsync(recipe.UserId, includeArchived, 2, 5, ct))
            .ReturnsAsync(((IReadOnlyList<Recipe>)new[] { recipe }, 8));

        var response = await new RecipeService(recipes.Object, products.Object).GetAllAsync(recipe.UserId, includeArchived, 2, 5, ct);

        Assert.Equal(8, response.TotalCount);
        Assert.Equal(2, response.Skip);
        Assert.Equal(5, response.Take);
        AssertRecipeResponse(recipe, Assert.Single(response.Items));
        recipes.Verify(r => r.GetByUserIdAsync(recipe.UserId, includeArchived, 2, 5, ct), Times.Once);
        recipes.VerifyNoOtherCalls();
        products.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(-1, 20, "skip")]
    [InlineData(0, 0, "take")]
    [InlineData(0, 101, "take")]
    public async Task GetAll_InvalidPagination_DoesNotAccessRepositories(int skip, int take, string field)
    {
        var recipes = new Mock<IRecipeRepository>(MockBehavior.Strict);
        var products = new Mock<IFoodProductRepository>(MockBehavior.Strict);

        var exception = await Assert.ThrowsAsync<ValidationException>(() => new RecipeService(recipes.Object, products.Object)
            .GetAllAsync(Guid.NewGuid(), skip: skip, take: take, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(field, Assert.Single(exception.ValidationResult.MemberNames));
        recipes.VerifyNoOtherCalls();
        products.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("active")]
    [InlineData("archived")]
    public async Task GetById_ReturnsSavedRecipeOrNull_WithoutRefreshingSources(string state)
    {
        var ct = TestContext.Current.CancellationToken;
        var recipe = SavedRecipe();
        recipe.IsArchived = state == "archived";
        var recipes = new Mock<IRecipeRepository>(MockBehavior.Strict);
        var products = new Mock<IFoodProductRepository>(MockBehavior.Strict);
        recipes.Setup(r => r.GetByIdForUserAsync(recipe.Id, recipe.UserId, ct)).ReturnsAsync(state == "missing" ? null : recipe);

        var response = await new RecipeService(recipes.Object, products.Object).GetByIdAsync(recipe.Id, recipe.UserId, ct);

        if (state == "missing")
            Assert.Null(response);
        else
        {
            Assert.NotNull(response);
            AssertRecipeResponse(recipe, response);
        }
        recipes.Verify(r => r.GetByIdForUserAsync(recipe.Id, recipe.UserId, ct), Times.Once);
        recipes.VerifyNoOtherCalls();
        products.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("active")]
    [InlineData("archived")]
    public async Task Archive_SavesOnlyFirstTransition_AndPreservesComposition(string state)
    {
        var ct = TestContext.Current.CancellationToken;
        var recipe = SavedRecipe();
        recipe.IsArchived = state == "archived";
        var row = Assert.Single(recipe.Ingredients);
        var recipes = new Mock<IRecipeRepository>(MockBehavior.Strict);
        var products = new Mock<IFoodProductRepository>(MockBehavior.Strict);
        recipes.Setup(r => r.GetOwnedByIdAsync(recipe.Id, recipe.UserId, ct)).ReturnsAsync(state == "missing" ? null : recipe);
        if (state == "active")
            recipes.Setup(r => r.SaveChangesAsync(ct)).ReturnsAsync(1);
        var service = new RecipeService(recipes.Object, products.Object);

        Assert.Equal(state != "missing", await service.ArchiveAsync(recipe.Id, recipe.UserId, ct));
        Assert.Equal(state != "missing", await service.ArchiveAsync(recipe.Id, recipe.UserId, ct));

        if (state != "missing")
            Assert.True(recipe.IsArchived);
        Assert.Same(row, Assert.Single(recipe.Ingredients));
        Assert.Equal("Сохранённый рецепт", recipe.Name);
        Assert.Equal(500m, recipe.FinishedWeightGrams);
        Assert.Equal("Снимок продукта", row.ProductNameSnapshot);
        Assert.Equal(12.34m, row.CarbsPer100GramsSnapshot);
        Assert.Equal(100m, row.WeightGrams);
        recipes.Verify(r => r.GetOwnedByIdAsync(recipe.Id, recipe.UserId, ct), Times.Exactly(2));
        if (state == "active")
            recipes.Verify(r => r.SaveChangesAsync(ct), Times.Once);
        recipes.VerifyNoOtherCalls();
        products.VerifyNoOtherCalls();
    }

    private static Recipe SavedRecipe() => new()
    {
        Id = Guid.NewGuid(), UserId = Guid.NewGuid(), Name = "Сохранённый рецепт", FinishedWeightGrams = 500m,
        Ingredients = new List<RecipeIngredient>
        {
            new() { Id = Guid.NewGuid(), FoodProductId = Guid.NewGuid(), WeightGrams = 100m, ProductNameSnapshot = "Снимок продукта", CarbsPer100GramsSnapshot = 12.34m }
        }
    };

    private static void AssertRecipeResponse(Recipe recipe, RecipeResponse response)
    {
        Assert.Equal(recipe.Id, response.Id);
        Assert.Equal(recipe.Name, response.Name);
        Assert.Equal(recipe.FinishedWeightGrams, response.FinishedWeightGrams);
        Assert.Equal(recipe.IsArchived, response.IsArchived);
        var saved = Assert.Single(recipe.Ingredients);
        var row = Assert.Single(response.Ingredients);
        Assert.Equal(saved.Id, row.Id);
        Assert.Equal(saved.FoodProductId, row.FoodProductId);
        Assert.Equal(saved.WeightGrams, row.WeightGrams);
        Assert.Equal(saved.ProductNameSnapshot, row.ProductNameSnapshot);
        Assert.Equal(saved.CarbsPer100GramsSnapshot, row.CarbsPer100GramsSnapshot);
    }

    [Fact]
    public async Task Create_AssignsOwnerAndCopiesSnapshotsBeforeSavingComposition()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = Guid.NewGuid();
        var common = new FoodProduct { Id = Guid.NewGuid(), Name = "Общий тестовый продукт", CarbsPer100Grams = 12.34m };
        var personal = new FoodProduct { Id = Guid.NewGuid(), OwnerId = userId, Name = "Личный тестовый продукт", CarbsPer100Grams = 0m };
        var recipes = new Mock<IRecipeRepository>(MockBehavior.Strict);
        var products = new Mock<IFoodProductRepository>(MockBehavior.Strict);
        products.Setup(r => r.GetAvailableByIdAsync(common.Id, userId, ct)).ReturnsAsync(common);
        products.Setup(r => r.GetAvailableByIdAsync(personal.Id, userId, ct)).ReturnsAsync(personal);
        Recipe? saved = null;
        recipes.Setup(r => r.AddAsync(It.IsAny<Recipe>(), ct))
            .Callback<Recipe, CancellationToken>((recipe, _) => saved = recipe).Returns(Task.CompletedTask);
        recipes.Setup(r => r.SaveChangesAsync(ct)).ReturnsAsync(3);
        var request = new CreateRecipeRequest("  Тестовый рецепт  ", 543.21m, new[]
        {
            new CreateRecipeIngredientRequest(common.Id, 123.45m),
            new CreateRecipeIngredientRequest(personal.Id, 200m)
        });

        var response = await new RecipeService(recipes.Object, products.Object).CreateAsync(userId, request, ct);

        Assert.NotNull(saved);
        Assert.NotEqual(Guid.Empty, saved.Id);
        Assert.Equal(userId, saved.UserId);
        Assert.Equal("Тестовый рецепт", saved.Name);
        Assert.Equal(543.21m, saved.FinishedWeightGrams);
        Assert.False(saved.IsArchived);
        Assert.Equal(saved.Id, response.Id);
        Assert.Equal(saved.Name, response.Name);
        Assert.Equal(saved.FinishedWeightGrams, response.FinishedWeightGrams);
        Assert.False(response.IsArchived);
        Assert.Equal(2, saved.Ingredients.Count);
        Assert.Equal(2, response.Ingredients.Count);
        Assert.Equal(2, saved.Ingredients.Select(i => i.Id).Distinct().Count());
        foreach (var row in saved.Ingredients)
        {
            Assert.NotEqual(Guid.Empty, row.Id);
            Assert.Equal(saved.Id, row.RecipeId);
            var source = row.FoodProductId == common.Id ? common : personal;
            var input = Assert.Single(request.Ingredients!, i => i!.FoodProductId == row.FoodProductId)!;
            Assert.Equal(input.WeightGrams, row.WeightGrams);
            Assert.Equal(source.Name, row.ProductNameSnapshot);
            Assert.Equal(source.CarbsPer100Grams, row.CarbsPer100GramsSnapshot);
            var output = Assert.Single(response.Ingredients, i => i.Id == row.Id);
            Assert.Equal(row.FoodProductId, output.FoodProductId);
            Assert.Equal(row.WeightGrams, output.WeightGrams);
            Assert.Equal(row.ProductNameSnapshot, output.ProductNameSnapshot);
            Assert.Equal(row.CarbsPer100GramsSnapshot, output.CarbsPer100GramsSnapshot);
        }
        common.Name = "Изменённый каталог";
        common.CarbsPer100Grams = 99m;
        var snapshot = Assert.Single(saved.Ingredients, i => i.FoodProductId == common.Id);
        Assert.Equal("Общий тестовый продукт", snapshot.ProductNameSnapshot);
        Assert.Equal(12.34m, snapshot.CarbsPer100GramsSnapshot);
        recipes.Verify(r => r.AddAsync(saved, ct), Times.Once);
        recipes.Verify(r => r.SaveChangesAsync(ct), Times.Once);
        products.Verify(r => r.GetAvailableByIdAsync(common.Id, userId, ct), Times.Once);
        products.Verify(r => r.GetAvailableByIdAsync(personal.Id, userId, ct), Times.Once);
        recipes.VerifyNoOtherCalls();
        products.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Create_UnavailableSecondProduct_DoesNotSaveAnyPart(bool archived)
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = Guid.NewGuid();
        var available = new FoodProduct { Id = Guid.NewGuid(), Name = "Доступный продукт", CarbsPer100Grams = 10m };
        var unavailableId = Guid.NewGuid();
        var recipes = new Mock<IRecipeRepository>(MockBehavior.Strict);
        var products = new Mock<IFoodProductRepository>(MockBehavior.Strict);
        products.Setup(r => r.GetAvailableByIdAsync(available.Id, userId, ct)).ReturnsAsync(available);
        FoodProduct? unavailable = archived ? new FoodProduct { Id = unavailableId, Name = "Архивный продукт", IsArchived = true } : null;
        products.Setup(r => r.GetAvailableByIdAsync(unavailableId, userId, ct)).ReturnsAsync(unavailable);
        var request = new CreateRecipeRequest("Рецепт", 500m, new[]
        {
            new CreateRecipeIngredientRequest(available.Id, 100m),
            new CreateRecipeIngredientRequest(unavailableId, 100m)
        });

        var exception = await Assert.ThrowsAsync<ValidationException>(() => new RecipeService(recipes.Object, products.Object).CreateAsync(userId, request, ct));

        Assert.Equal("ingredients[1].foodProductId", Assert.Single(exception.ValidationResult.MemberNames));
        recipes.VerifyNoOtherCalls();
        products.Verify(r => r.GetAvailableByIdAsync(available.Id, userId, ct), Times.Once);
        products.Verify(r => r.GetAvailableByIdAsync(unavailableId, userId, ct), Times.Once);
        products.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Create_InvalidRequest_DoesNotAccessRepositories()
    {
        var recipes = new Mock<IRecipeRepository>(MockBehavior.Strict);
        var products = new Mock<IFoodProductRepository>(MockBehavior.Strict);
        var request = new CreateRecipeRequest("Рецепт", 500m, new[] { new CreateRecipeIngredientRequest(Guid.NewGuid(), 0m) });

        var exception = await Assert.ThrowsAsync<ValidationException>(() => new RecipeService(recipes.Object, products.Object)
            .CreateAsync(Guid.NewGuid(), request, TestContext.Current.CancellationToken));

        Assert.Equal("ingredients[0].weightGrams", Assert.Single(exception.ValidationResult.MemberNames));
        recipes.VerifyNoOtherCalls();
        products.VerifyNoOtherCalls();
    }
}
