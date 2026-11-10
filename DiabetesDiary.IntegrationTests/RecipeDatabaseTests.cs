using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class RecipeDatabaseTests : IClassFixture<ApiFixture>
{
    private readonly ApiFixture _fixture;

    public RecipeDatabaseTests(ApiFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Recipe_PreservesValuesAndSnapshotsAfterCatalogEditAndArchive()
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var recipe = CreateRecipe();
        var ingredient = Assert.Single(recipe.Ingredients);
        db.Recipes.Add(recipe);
        await db.SaveChangesAsync(ct);

        ingredient.FoodProduct.Name = "Исправленный продукт";
        ingredient.FoodProduct.CarbsPer100Grams = 99.99m;
        ingredient.FoodProduct.IsArchived = true;
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        var saved = await db.Recipes.Include(r => r.Ingredients).ThenInclude(i => i.FoodProduct)
                                    .SingleAsync(r => r.Id == recipe.Id, ct);
        Assert.Equal(recipe.UserId, saved.UserId);
        Assert.Equal("Тестовый рецепт", saved.Name);
        Assert.Equal(543.21m, saved.FinishedWeightGrams);
        Assert.False(saved.IsArchived);

        var snapshot = Assert.Single(saved.Ingredients);
        Assert.Equal(ingredient.Id, snapshot.Id);
        Assert.Equal(recipe.Id, snapshot.RecipeId);
        Assert.Equal(ingredient.FoodProductId, snapshot.FoodProductId);
        Assert.Equal(123.45m, snapshot.WeightGrams);
        Assert.Equal("Исходный продукт", snapshot.ProductNameSnapshot);
        Assert.Equal(12.34m, snapshot.CarbsPer100GramsSnapshot);
        Assert.Equal("Исправленный продукт", snapshot.FoodProduct.Name);
        Assert.Equal(99.99m, snapshot.FoodProduct.CarbsPer100Grams);
        Assert.True(snapshot.FoodProduct.IsArchived);
    }

    [Theory]
    [InlineData(0.01, 0)]
    [InlineData(100000, 100)]
    public async Task BoundaryValues_ArePreserved(double weight, int carbs)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var recipe = CreateRecipe();
        var ingredient = Assert.Single(recipe.Ingredients);
        recipe.FinishedWeightGrams = (decimal)weight;
        ingredient.WeightGrams = (decimal)weight;
        ingredient.CarbsPer100GramsSnapshot = carbs;
        db.Recipes.Add(recipe);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        var saved = await db.Recipes.Include(r => r.Ingredients).SingleAsync(r => r.Id == recipe.Id, ct);
        Assert.Equal((decimal)weight, saved.FinishedWeightGrams);

        var row = Assert.Single(saved.Ingredients);
        Assert.Equal((decimal)weight, row.WeightGrams);
        Assert.Equal((decimal)carbs, row.CarbsPer100GramsSnapshot);
    }

    [Theory]
    [InlineData("recipe-name", "CK_Recipes_Name_NotBlank")]
    [InlineData("finished-zero", "CK_Recipes_FinishedWeightGrams_Range")]
    [InlineData("finished-negative", "CK_Recipes_FinishedWeightGrams_Range")]
    [InlineData("finished-above", "CK_Recipes_FinishedWeightGrams_Range")]
    [InlineData("ingredient-name", "CK_RecipeIngredients_ProductNameSnapshot_NotBlank")]
    [InlineData("weight-zero", "CK_RecipeIngredients_WeightGrams_Range")]
    [InlineData("weight-negative", "CK_RecipeIngredients_WeightGrams_Range")]
    [InlineData("weight-above", "CK_RecipeIngredients_WeightGrams_Range")]
    [InlineData("carbs-negative", "CK_RecipeIngredients_CarbsPer100GramsSnapshot_Range")]
    [InlineData("carbs-above", "CK_RecipeIngredients_CarbsPer100GramsSnapshot_Range")]
    public async Task InvalidValue_RejectsAndRollsBackWholeGraph(string scenario, string constraint)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var recipe = CreateRecipe();
        var ingredient = Assert.Single(recipe.Ingredients);
        switch (scenario)
        {
            case "recipe-name": recipe.Name = "   "; break;
            case "finished-zero": recipe.FinishedWeightGrams = 0m; break;
            case "finished-negative": recipe.FinishedWeightGrams = -0.01m; break;
            case "finished-above": recipe.FinishedWeightGrams = 100000.01m; break;
            case "ingredient-name": ingredient.ProductNameSnapshot = "   "; break;
            case "weight-zero": ingredient.WeightGrams = 0m; break;
            case "weight-negative": ingredient.WeightGrams = -0.01m; break;
            case "weight-above": ingredient.WeightGrams = 100000.01m; break;
            case "carbs-negative": ingredient.CarbsPer100GramsSnapshot = -0.01m; break;
            case "carbs-above": ingredient.CarbsPer100GramsSnapshot = 100.01m; break;
            default: throw new ArgumentOutOfRangeException(nameof(scenario));
        }

        db.Recipes.Add(recipe);
        await AssertSaveFailsAsync(db, PostgresErrorCodes.CheckViolation, constraint);
        db.ChangeTracker.Clear();

        Assert.False(await db.Recipes.AnyAsync(r => r.Id == recipe.Id, ct));
        Assert.False(await db.RecipeIngredients.AnyAsync(i => i.RecipeId == recipe.Id, ct));
        Assert.False(await db.FoodProducts.AnyAsync(p => p.Id == ingredient.FoodProductId, ct));
        Assert.False(await db.Users.AnyAsync(u => u.Id == recipe.UserId, ct));
    }

    [Theory]
    [InlineData("owner", "FK_Recipes_AspNetUsers_UserId")]
    [InlineData("product", "FK_RecipeIngredients_FoodProducts_FoodProductId")]
    [InlineData("recipe", "FK_RecipeIngredients_Recipes_RecipeId")]
    public async Task UnknownParent_IsRejected(string parent, string constraint)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var recipe = CreateRecipe();
        var ingredient = Assert.Single(recipe.Ingredients);

        if (parent == "recipe")
        {
            ingredient.Recipe = null!;
            ingredient.RecipeId = Guid.NewGuid();
            db.RecipeIngredients.Add(ingredient);
        }
        else
        {
            if (parent == "owner")
            {
                recipe.User = null!;
                recipe.UserId = Guid.NewGuid();
            }
            else
            {
                ingredient.FoodProduct = null!;
                ingredient.FoodProductId = Guid.NewGuid();
            }
            db.Recipes.Add(recipe);
        }

        await AssertSaveFailsAsync(db, PostgresErrorCodes.ForeignKeyViolation, constraint);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReferencedProductOrOwner_CannotBeDeleted(bool deleteOwner)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var recipe = CreateRecipe();
        var ingredient = Assert.Single(recipe.Ingredients);
        db.Recipes.Add(recipe);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        // ExecuteDelete проверяет ограничения самой БД без удаления связей через EF.
        var exception = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            if (deleteOwner)
                await db.Users.Where(u => u.Id == recipe.UserId).ExecuteDeleteAsync(ct);
            else
                await db.FoodProducts.Where(p => p.Id == ingredient.FoodProductId).ExecuteDeleteAsync(ct);
        });

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, exception.SqlState);
        Assert.Equal(deleteOwner ? "FK_Recipes_AspNetUsers_UserId" : "FK_RecipeIngredients_FoodProducts_FoodProductId", exception.ConstraintName);
        Assert.True(await db.Recipes.AnyAsync(r => r.Id == recipe.Id, ct));
        Assert.True(await db.RecipeIngredients.AnyAsync(i => i.Id == ingredient.Id, ct));
        Assert.True(await db.Users.AnyAsync(u => u.Id == recipe.UserId, ct));
        Assert.True(await db.FoodProducts.AnyAsync(p => p.Id == ingredient.FoodProductId, ct));
    }

    [Fact]
    public async Task DeleteRecipe_DeletesIngredientsButPreservesProductAndOwner()
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var recipe = CreateRecipe();
        var ingredient = Assert.Single(recipe.Ingredients);
        db.Recipes.Add(recipe);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        Assert.Equal(1, await db.Recipes.Where(r => r.Id == recipe.Id).ExecuteDeleteAsync(ct));
        Assert.False(await db.Recipes.AnyAsync(r => r.Id == recipe.Id, ct));
        Assert.False(await db.RecipeIngredients.AnyAsync(i => i.RecipeId == recipe.Id, ct));
        Assert.True(await db.FoodProducts.AnyAsync(p => p.Id == ingredient.FoodProductId, ct));
        Assert.True(await db.Users.AnyAsync(u => u.Id == recipe.UserId, ct));
    }

    private static Recipe CreateRecipe()
    {
        var recipe = new Recipe
        {
            Id = Guid.NewGuid(),
            User = new ApplicationUser { Id = Guid.NewGuid(), UserName = $"recipe-test-{Guid.NewGuid():N}" },
            Name = "Тестовый рецепт",
            FinishedWeightGrams = 543.21m
        };
        recipe.UserId = recipe.User.Id;

        var product = new FoodProduct
        {
            Id = Guid.NewGuid(),
            Name = "Исходный продукт",
            CarbsPer100Grams = 12.34m
        };

        recipe.Ingredients.Add(new RecipeIngredient
        {
            Id = Guid.NewGuid(),
            Recipe = recipe,
            RecipeId = recipe.Id,
            FoodProduct = product,
            FoodProductId = product.Id,
            WeightGrams = 123.45m,
            ProductNameSnapshot = product.Name,
            CarbsPer100GramsSnapshot = product.CarbsPer100Grams
        });

        return recipe;
    }

    private static async Task AssertSaveFailsAsync(ApplicationDbContext db, string code, string constraint)
    {
        var exception = await Assert.ThrowsAsync<DbUpdateException>(async () =>
            await db.SaveChangesAsync(TestContext.Current.CancellationToken));

        var postgres = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(code, postgres.SqlState);
        Assert.Equal(constraint, postgres.ConstraintName);
    }
}
