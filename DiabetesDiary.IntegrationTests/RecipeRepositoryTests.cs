using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Interfaces;
using DiabetesDiary.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class RecipeRepositoryTests : IClassFixture<ApiFixture>
{
    private readonly ApiFixture _fixture;

    public RecipeRepositoryTests(ApiFixture fixture) => _fixture = fixture;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Read_LoadsIngredientsAndHidesForeignRecipes(bool forEditing)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var repository = scope.ServiceProvider.GetRequiredService<IRecipeRepository>();
        var ct = TestContext.Current.CancellationToken;
        var own = CreateRecipe(CreateUser());
        var foreign = CreateRecipe(CreateUser());
        db.Recipes.AddRange(own, foreign);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        Task<Recipe?> Read(Guid id) => forEditing ? repository.GetOwnedByIdAsync(id, own.UserId, ct) : repository.GetByIdForUserAsync(id, own.UserId, ct);
        var saved = await Read(own.Id);
        Assert.NotNull(saved);
        Assert.Equal(own.Ingredients.Single().Id, Assert.Single(saved.Ingredients).Id);
        Assert.Equal("Снимок продукта", saved.Ingredients.Single().ProductNameSnapshot);
        Assert.Null(await Read(foreign.Id));
        Assert.Null(await Read(Guid.NewGuid()));
        Assert.Equal(forEditing ? EntityState.Unchanged : EntityState.Detached, db.Entry(saved).State);
        Assert.Equal(forEditing ? EntityState.Unchanged : EntityState.Detached, db.Entry(saved.Ingredients.Single()).State);
    }

    [Fact]
    public async Task List_FiltersOwnerAndArchive_AndPaginatesIdenticalNames()
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var repository = scope.ServiceProvider.GetRequiredService<IRecipeRepository>();
        var ct = TestContext.Current.CancellationToken;
        var user = CreateUser();
        var active = new[] { CreateRecipe(user), CreateRecipe(user) };
        var archived = CreateRecipe(user);
        archived.IsArchived = true;
        db.Recipes.AddRange(active);
        db.Recipes.AddRange(archived, CreateRecipe(CreateUser()));
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        var ids = new List<Guid>();
        for (var skip = 0; skip < active.Length; skip++)
        {
            var page = await repository.GetByUserIdAsync(user.Id, skip: skip, take: 1, cancellationToken: ct);
            Assert.Equal(2, page.TotalCount);
            var recipe = Assert.Single(page.Items);
            Assert.Single(recipe.Ingredients);
            ids.Add(recipe.Id);
        }
        Assert.Equal(active.Select(r => r.Id).OrderBy(id => id), ids);
        var all = await repository.GetByUserIdAsync(user.Id, includeArchived: true, cancellationToken: ct);
        Assert.Equal(3, all.TotalCount);
        Assert.Contains(all.Items, r => r.Id == archived.Id);
        Assert.All(all.Items, r => Assert.Equal(user.Id, r.UserId));
        var beyond = await repository.GetByUserIdAsync(user.Id, skip: 2, cancellationToken: ct);
        Assert.Equal(2, beyond.TotalCount);
        Assert.Empty(beyond.Items);
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Fact]
    public async Task Edit_PreservesKeptSnapshot_AddsAndRemovesIngredients_AndArchives()
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var repository = scope.ServiceProvider.GetRequiredService<IRecipeRepository>();
        var ct = TestContext.Current.CancellationToken;
        var recipe = CreateRecipe(CreateUser());
        var kept = recipe.Ingredients.Single();
        var removed = CreateIngredient();
        recipe.Ingredients.Add(removed);
        await repository.AddAsync(recipe, ct);
        await repository.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        var editable = await repository.GetOwnedByIdAsync(recipe.Id, recipe.UserId, ct);
        Assert.NotNull(editable);
        editable.Ingredients.Single(i => i.Id == kept.Id).WeightGrams = 200m;
        editable.Ingredients.Remove(editable.Ingredients.Single(i => i.Id == removed.Id));
        var added = CreateIngredient();
        editable.Ingredients.Add(added);
        repository.AddIngredient(added);
        editable.IsArchived = true;
        await repository.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        var saved = await repository.GetByIdForUserAsync(recipe.Id, recipe.UserId, ct);
        Assert.NotNull(saved);
        Assert.True(saved.IsArchived);
        Assert.Equal(new[] { kept.Id, added.Id }.OrderBy(id => id), saved.Ingredients.Select(i => i.Id).OrderBy(id => id));
        var savedKept = saved.Ingredients.Single(i => i.Id == kept.Id);
        Assert.Equal(200m, savedKept.WeightGrams);
        Assert.Equal(kept.ProductNameSnapshot, savedKept.ProductNameSnapshot);
        Assert.Equal(kept.CarbsPer100GramsSnapshot, savedKept.CarbsPer100GramsSnapshot);
        Assert.False(await db.RecipeIngredients.AnyAsync(i => i.Id == removed.Id, ct));
        Assert.Equal(0, (await repository.GetByUserIdAsync(recipe.UserId, cancellationToken: ct)).TotalCount);
    }

    private static ApplicationUser CreateUser() => new() { Id = Guid.NewGuid(), UserName = $"recipe-repository-{Guid.NewGuid():N}" };

    private static Recipe CreateRecipe(ApplicationUser user) => new()
    {
        Id = Guid.NewGuid(), User = user, UserId = user.Id, Name = "Одинаковое название", FinishedWeightGrams = 500m,
        Ingredients = new List<RecipeIngredient> { CreateIngredient() }
    };

    private static RecipeIngredient CreateIngredient() => new()
    {
        Id = Guid.NewGuid(), WeightGrams = 100m, ProductNameSnapshot = "Снимок продукта", CarbsPer100GramsSnapshot = 12.34m,
        FoodProduct = new FoodProduct { Id = Guid.NewGuid(), Name = "Тестовый продукт", CarbsPer100Grams = 12.34m }
    };
}
