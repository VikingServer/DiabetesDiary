using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using DiabetesDiary.Api.Dtos.Auth;
using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Dtos.Recipes;
using DiabetesDiary.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class RecipesApiTests : IClassFixture<ApiFixture>
{
    private readonly ApiFixture _fixture;

    public RecipesApiTests(ApiFixture fixture) => _fixture = fixture;

    [Theory]
    [InlineData("GET", "")]
    [InlineData("GET", "/{id}")]
    [InlineData("POST", "")]
    [InlineData("POST", "/{id}/archive")]
    public async Task WithoutAuthentication_Returns401(string method, string suffix)
    {
        using var client = _fixture.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), "/api/recipes" + suffix.Replace("{id}", Guid.NewGuid().ToString()));
        if (method == "POST" && suffix == "")
            request.Content = JsonContent.Create(Body(Guid.NewGuid()));
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CreateReadAndArchive_PreserveCompositionAndSnapshots()
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var ct = TestContext.Current.CancellationToken;
        var product = await SeedProductAsync(account.UserId);
        using var response = await client.PostAsJsonAsync("/api/recipes", Body(product.Id), ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        var created = await response.Content.ReadFromJsonAsync<RecipeResponse>(ct);
        Assert.NotNull(created);
        Assert.NotEqual(Guid.Empty, created.Id);
        Assert.Equal("Тестовый рецепт", created.Name);
        Assert.Equal(500.25m, created.FinishedWeightGrams);
        Assert.False(created.IsArchived);
        var row = Assert.Single(created.Ingredients);
        Assert.NotEqual(Guid.Empty, row.Id);
        Assert.Equal(product.Id, row.FoodProductId);
        Assert.Equal(123.45m, row.WeightGrams);
        Assert.Equal(product.Name, row.ProductNameSnapshot);
        Assert.Equal(12.34m, row.CarbsPer100GramsSnapshot);
        Assert.Equal($"/api/recipes/{created.Id}", new Uri(client.BaseAddress!, response.Headers.Location).AbsolutePath);

        await using (var scope = _fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var saved = await db.Recipes.Include(r => r.Ingredients).SingleAsync(r => r.Id == created.Id, ct);
            Assert.Equal(account.UserId, saved.UserId);
            Assert.Equal(row.Id, Assert.Single(saved.Ingredients).Id);
            var source = await db.FoodProducts.SingleAsync(p => p.Id == product.Id, ct);
            source.Name = "Изменённый каталог";
            source.CarbsPer100Grams = 99m;
            source.IsArchived = true;
            await db.SaveChangesAsync(ct);
        }
        var read = await client.GetFromJsonAsync<RecipeResponse>(response.Headers.Location, ct);
        Assert.NotNull(read);
        Assert.Equal(row, Assert.Single(read.Ingredients));
        var active = await client.GetFromJsonAsync<RecipeListResponse>("/api/recipes", ct);
        Assert.NotNull(active);
        Assert.Equal(1, active.TotalCount);
        Assert.Equal(created.Id, Assert.Single(active.Items).Id);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var archived = await client.PostAsync($"/api/recipes/{created.Id}/archive", null, ct);
            Assert.Equal(HttpStatusCode.NoContent, archived.StatusCode);
            Assert.Empty(await archived.Content.ReadAsByteArrayAsync(ct));
        }
        active = await client.GetFromJsonAsync<RecipeListResponse>("/api/recipes", ct);
        Assert.NotNull(active);
        Assert.Equal(0, active.TotalCount);
        Assert.Empty(active.Items);
        var all = await client.GetFromJsonAsync<RecipeListResponse>("/api/recipes?includeArchived=true", ct);
        Assert.NotNull(all);
        Assert.Equal(1, all.TotalCount);
        Assert.True(Assert.Single(all.Items).IsArchived);
        read = await client.GetFromJsonAsync<RecipeResponse>($"/api/recipes/{created.Id}", ct);
        Assert.NotNull(read);
        Assert.True(read.IsArchived);
        Assert.Equal(row, Assert.Single(read.Ingredients));
    }

    [Fact]
    public async Task ForeignAndMissingRecipes_AreHiddenAndCannotBeArchived()
    {
        var owner = await RegisterAsync();
        using var ownerClient = owner.Client;
        var other = await RegisterAsync();
        using var otherClient = other.Client;
        var ct = TestContext.Current.CancellationToken;
        var product = await SeedProductAsync(null);
        var recipe = await CreateAsync(ownerClient, product.Id);
        foreach (var id in new[] { recipe.Id, Guid.NewGuid() })
        {
            using var read = await otherClient.GetAsync($"/api/recipes/{id}", ct);
            Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
            using var archive = await otherClient.PostAsync($"/api/recipes/{id}/archive", null, ct);
            Assert.Equal(HttpStatusCode.NotFound, archive.StatusCode);
        }
        var list = await otherClient.GetFromJsonAsync<RecipeListResponse>("/api/recipes?includeArchived=true", ct);
        Assert.NotNull(list);
        Assert.Equal(0, list.TotalCount);
        Assert.Empty(list.Items);
        var unchanged = await ownerClient.GetFromJsonAsync<RecipeResponse>($"/api/recipes/{recipe.Id}", ct);
        Assert.NotNull(unchanged);
        Assert.False(unchanged.IsArchived);
    }

    [Fact]
    public async Task Pagination_UsesStableOrderAndFilteredTotalCount()
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var ct = TestContext.Current.CancellationToken;
        var product = await SeedProductAsync(null);
        var recipes = new[] { await CreateAsync(client, product.Id), await CreateAsync(client, product.Id), await CreateAsync(client, product.Id) };
        var actualIds = new List<Guid>();
        for (var skip = 0; skip < recipes.Length; skip++)
        {
            var page = await client.GetFromJsonAsync<RecipeListResponse>($"/api/recipes?skip={skip}&take=1", ct);
            Assert.NotNull(page);
            Assert.Equal(3, page.TotalCount);
            Assert.Equal(skip, page.Skip);
            Assert.Equal(1, page.Take);
            actualIds.Add(Assert.Single(page.Items).Id);
        }
        Assert.Equal(recipes.Select(r => r.Id).OrderBy(id => id), actualIds);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("foreign")]
    [InlineData("archived")]
    public async Task UnavailableSecondProduct_RejectsWholeRecipe(string reason)
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var ct = TestContext.Current.CancellationToken;
        var available = await SeedProductAsync(null);
        var badId = Guid.NewGuid();
        if (reason == "archived")
            badId = (await SeedProductAsync(account.UserId, archived: true)).Id;
        if (reason == "foreign")
        {
            var other = await RegisterAsync();
            using var otherClient = other.Client;
            badId = (await SeedProductAsync(other.UserId)).Id;
        }
        var body = Body(available.Id);
        body["ingredients"]!.AsArray().Add(new JsonObject { ["foodProductId"] = badId.ToString(), ["weightGrams"] = 100m });
        using var response = await client.PostAsJsonAsync("/api/recipes", body, ct);
        await ExpectProblemAsync(response, "ingredients[1].foodProductId");
        await AssertNoRecipesAsync(account.UserId);
    }

    [Theory]
    [InlineData("skip=-1", "skip")]
    [InlineData("take=0", "take")]
    [InlineData("take=101", "take")]
    [InlineData("take=bad", "take")]
    [InlineData("includeArchived=bad", "includeArchived")]
    public async Task InvalidQuery_ReturnsFieldError(string query, string field)
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        using var response = await client.GetAsync("/api/recipes?" + query, TestContext.Current.CancellationToken);
        await ExpectProblemAsync(response, field);
    }

    [Theory]
    [InlineData("name", "\" \"", "name")]
    [InlineData("finishedWeightGrams", "0", "finishedWeightGrams")]
    [InlineData("finishedWeightGrams", "12.345", "finishedWeightGrams")]
    [InlineData("ingredients", "[]", "ingredients")]
    [InlineData("ingredients", "null", "ingredients")]
    [InlineData("ingredients", "[null]", "ingredients[0]")]
    [InlineData("userId", "null", null)]
    public async Task InvalidBody_DoesNotSaveRecipe(string property, string json, string? field)
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var product = await SeedProductAsync(account.UserId);
        var body = Body(product.Id);
        body[property] = JsonNode.Parse(json);
        using var response = await client.PostAsJsonAsync("/api/recipes", body, TestContext.Current.CancellationToken);
        await ExpectProblemAsync(response, field);
        await AssertNoRecipesAsync(account.UserId);
    }

    private async Task AssertNoRecipesAsync(Guid userId)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;
        Assert.False(await db.Recipes.AnyAsync(r => r.UserId == userId, ct));
        Assert.False(await db.RecipeIngredients.AnyAsync(i => i.Recipe.UserId == userId, ct));
    }

    private async Task<FoodProduct> SeedProductAsync(Guid? ownerId, bool archived = false)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var product = new FoodProduct { Id = Guid.NewGuid(), OwnerId = ownerId, Name = "Тестовый продукт", CarbsPer100Grams = 12.34m, IsArchived = archived };
        db.FoodProducts.Add(product);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return product;
    }

    private async Task<(HttpClient Client, Guid UserId)> RegisterAsync()
    {
        var client = _fixture.CreateClient();
        try
        {
            var suffix = Guid.NewGuid().ToString("N");
            using var response = await client.PostAsJsonAsync("/api/auth/register", new
            {
                userName = "recipe" + suffix, email = $"recipe{suffix}@example.com", password = "Test!" + Guid.NewGuid().ToString("N")
            }, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(TestContext.Current.CancellationToken);
            Assert.NotNull(auth);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
            var profile = await client.GetFromJsonAsync<JsonElement>("/api/users/me", TestContext.Current.CancellationToken);
            return (client, profile.GetProperty("id").GetGuid());
        }
        catch { client.Dispose(); throw; }
    }

    private static async Task<RecipeResponse> CreateAsync(HttpClient client, Guid productId)
    {
        using var response = await client.PostAsJsonAsync("/api/recipes", Body(productId), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var recipe = await response.Content.ReadFromJsonAsync<RecipeResponse>(TestContext.Current.CancellationToken);
        Assert.NotNull(recipe);
        return recipe;
    }

    private static async Task ExpectProblemAsync(HttpResponseMessage response, string? field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(TestContext.Current.CancellationToken);
        Assert.NotNull(problem);
        Assert.Equal(400, problem.Status);
        Assert.NotEmpty(problem.Errors);
        if (field is not null)
            Assert.Contains(problem.Errors.Keys, key => key.Equals(field, StringComparison.OrdinalIgnoreCase) || key.EndsWith("." + field, StringComparison.OrdinalIgnoreCase));
    }

    private static JsonObject Body(Guid productId) => JsonSerializer.SerializeToNode(new
    {
        name = "  Тестовый рецепт  ", finishedWeightGrams = 500.25m,
        ingredients = new[] { new { foodProductId = productId, weightGrams = 123.45m } }
    })!.AsObject();
}
