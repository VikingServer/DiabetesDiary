using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using DiabetesDiary.Controllers;
using DiabetesDiary.Services;
using System.Security.Claims;
using SkiaSharp;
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

    [Fact]
    public async Task Photo_Replacement_UpdatesSingleDatabaseRow()
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var product = await SeedProductAsync(account.UserId);
        var recipe = await CreateAsync(client, product.Id);
        var path = $"/api/recipes/{recipe.Id}/photo";
        var ct = TestContext.Current.CancellationToken;

        using var missing = await client.GetAsync(path, ct);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        foreach (var color in new[] { "black", "white" })
        {
            var bytes = PhotoBytes(color);
            using var put = await UploadAsync(client, path, bytes);
            Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);

            using var get = await client.GetAsync(path, ct);
            Assert.Equal(HttpStatusCode.OK, get.StatusCode);
            Assert.Equal("image/png", get.Content.Headers.ContentType?.MediaType);
            Assert.Equal(bytes, await get.Content.ReadAsByteArrayAsync(ct));

            using var scope = _fixture.Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var photo = await db.RecipePhotos.AsNoTracking().SingleAsync(item => item.RecipeId == recipe.Id, ct);
            Assert.Equal(bytes, photo.Content);
            Assert.Equal("image/png", photo.ContentType);
        }
    }

    [Fact]
    public async Task Photo_OtherUser_CannotCreateReadOrReplace()
    {
        var owner = await RegisterAsync();
        using var client = owner.Client;
        using var other = (await RegisterAsync()).Client;
        var product = await SeedProductAsync(owner.UserId);
        var recipe = await CreateAsync(client, product.Id);
        var path = $"/api/recipes/{recipe.Id}/photo";
        var ct = TestContext.Current.CancellationToken;
        var original = PhotoBytes("black");

        using var create = await UploadAsync(other, path, PhotoBytes("white"));
        Assert.Equal(HttpStatusCode.NotFound, create.StatusCode);
        using var missing = await client.GetAsync(path, ct);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        using var put = await UploadAsync(client, path, original);
        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);
        using var read = await other.GetAsync(path, ct);
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        using var replace = await UploadAsync(other, path, PhotoBytes("white"));
        Assert.Equal(HttpStatusCode.NotFound, replace.StatusCode);
        Assert.Equal(original, await client.GetByteArrayAsync(path, ct));
    }

    [Theory]
    [InlineData("jpeg", HttpStatusCode.BadRequest)]
    [InlineData("png", HttpStatusCode.BadRequest)]
    [InlineData("webp", HttpStatusCode.BadRequest)]
    [InlineData("width", HttpStatusCode.BadRequest)]
    [InlineData("animation", HttpStatusCode.BadRequest)]
    [InlineData("damagedPixels", HttpStatusCode.BadRequest)]
    [InlineData("pixels", HttpStatusCode.BadRequest)]
    [InlineData("oversized", HttpStatusCode.RequestEntityTooLarge)]
    public async Task Photo_RejectedReplacement_PreservesOriginal(string scenario, HttpStatusCode expected)
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var product = await SeedProductAsync(account.UserId);
        var recipe = await CreateAsync(client, product.Id);
        var path = $"/api/recipes/{recipe.Id}/photo";
        var original = PhotoBytes("black");
        using var saved = await UploadAsync(client, path, original);
        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);

        byte[] invalid = scenario switch
        {
            "jpeg" => [255, 216, 255, 0, 0, 0, 0, 0, 0, 0, 0, 0],
            "png" => PhotoBytes("white")[..33],
            "webp" => "RIFF0000WEBP"u8.ToArray(),
            // Two synthetic 2x2 WebP frames, red and blue.
            "animation" => Convert.FromBase64String(
                "UklGRoQAAABXRUJQVlA4WAoAAAACAAAAAQAAAQAAQU5JTQYAAAAAAAAAAABBTk1GKAAAAAAAAAAAAAEAAAEAAGQAAAJWUDhMDwAAAC8BQAAABxD9j/4HIqL/AQBBTk1GKAAAAAAAAAAAAAEAAAEAAGQAAABWUDhMDwAAAC8BQAAABxDR//4HIqL/AQA="),
            "damagedPixels" => CorruptPixels(),
            "width" => LargePng(8193, 1),
            "pixels" => LargePng(4001, 4000),
            "oversized" => new byte[5 * 1024 * 1024 + 1],
            _ => throw new ArgumentOutOfRangeException(nameof(scenario))
        };

        using var response = await UploadAsync(client, path, invalid);
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(original, await client.GetByteArrayAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Photo_ExactlyFiveMiB_CanBeSaved()
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var product = await SeedProductAsync(account.UserId);
        var recipe = await CreateAsync(client, product.Id);
        var path = $"/api/recipes/{recipe.Id}/photo";
        var bytes = CreateBoundaryJpeg();
        Assert.Equal(5 * 1024 * 1024, bytes.Length);
        using var response = await UploadAsync(client, path, bytes);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(bytes, await client.GetByteArrayAsync(path, TestContext.Current.CancellationToken));
    }

    private static byte[] CorruptPixels()
    {
        var bytes = PhotoBytes("white");
        var offset = bytes.AsSpan().IndexOf("IDAT"u8);
        Assert.True(offset > 0);
        bytes[offset + 4] = 0;
        using var codec = SKCodec.Create(new MemoryStream(bytes));
        Assert.NotNull(codec);
        Assert.Equal(1, codec.Info.Width);
        Assert.Equal(1, codec.Info.Height);
        return bytes;
    }

    [Fact]
    public async Task Photo_WebP_ReturnsOriginalBytesAndMediaType()
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var product = await SeedProductAsync(account.UserId);
        var recipe = await CreateAsync(client, product.Id);
        var path = $"/api/recipes/{recipe.Id}/photo";
        var bytes = EncodeImage(2, 2, SKColors.Blue, SKEncodedImageFormat.Webp);
        using var put = await UploadAsync(client, path, bytes);
        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);
        var ct = TestContext.Current.CancellationToken;
        using var get = await client.GetAsync(path, ct);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.Equal("image/webp", get.Content.Headers.ContentType?.MediaType);
        Assert.Equal(bytes, await get.Content.ReadAsByteArrayAsync(ct));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Photo_Kestrel_RejectsOversizedMultipartAndPreservesOriginal(bool chunked)
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var product = await SeedProductAsync(account.UserId);
        var recipe = await CreateAsync(client, product.Id);
        var path = $"/api/recipes/{recipe.Id}/photo";
        var original = PhotoBytes("black");
        using var saved = await UploadAsync(client, path, original);
        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);

        // TestServer does not enforce Kestrel request limits. Reuse the fixture's database and service.
        using var scope = _fixture.Factory.Services.CreateScope();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseKestrel().UseUrls("http://127.0.0.1:0");
        builder.Services.AddControllers().AddApplicationPart(typeof(RecipePhotosController).Assembly);
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton(scope.ServiceProvider.GetRequiredService<IRecipePhotoService>());
        await using var app = builder.Build();
        app.Use(async (context, next) =>
        {
            if (context.Request.ContentLength.HasValue == chunked)
            {
                context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                return;
            }

            context.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, account.UserId.ToString())], "Test"));
            await next();
        });
        app.UseAuthorization();
        app.MapControllers();
        var ct = TestContext.Current.CancellationToken;
        await app.StartAsync(ct);
        using var http = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        http.DefaultRequestHeaders.ExpectContinue = true;
        if (chunked)
            http.DefaultRequestHeaders.TransferEncodingChunked = true;
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(new byte[65537]), "padding");
        form.Add(new ByteArrayContent(CreateBoundaryJpeg()), "photo", "test.jpg");
        using var response = await http.PutAsync(path, form, ct);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal(original, await client.GetByteArrayAsync(path, ct));
    }

    private static byte[] CreateBoundaryJpeg()
    {
        var bytes = EncodeImage(1, 1, SKColors.Black, SKEncodedImageFormat.Jpeg);
        using var result = new MemoryStream();
        result.Write(bytes, 0, 2);
        // JPEG COM segments contain a two-byte length including the length field.
        var remaining = 5 * 1024 * 1024 - bytes.Length;
        while (remaining > 0)
        {
            var size = Math.Min(remaining, 65000);
            if (remaining > size && remaining - size < 4)
                size -= 4;

            result.Write([255, 254, (byte)((size - 2) >> 8), (byte)(size - 2)]);
            result.Write(new byte[size - 4]);
            remaining -= size;
        }

        result.Write(bytes.AsSpan(2));
        return result.ToArray();
    }

    private static byte[] LargePng(int width, int height) =>
        EncodeImage(width, height, SKColors.Black, SKEncodedImageFormat.Png);

    private static byte[] PhotoBytes(string color) =>
        EncodeImage(1, 1, color == "black" ? SKColors.Black : SKColors.White, SKEncodedImageFormat.Png);

    private static byte[] EncodeImage(int width, int height, SKColor color, SKEncodedImageFormat format)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(color);
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(format, 90);
        return encoded.ToArray();
    }

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, string path, byte[] bytes)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(bytes), "photo", "test.png");
        return await client.PutAsync(path, form, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("GET", "/{id}/photo")]
    [InlineData("PUT", "/{id}/photo")]
    [InlineData("GET", "")]
    [InlineData("GET", "/{id}")]
    [InlineData("PUT", "/{id}")]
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

    [Fact]
    public async Task Update_ChangesAddsAndRemovesIngredients_AndPreservesOwner()
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var ct = TestContext.Current.CancellationToken;
        var product = await SeedProductAsync(account.UserId);
        var removedProduct = await SeedProductAsync(null);
        var newProduct = await SeedProductAsync(account.UserId);
        var body = Body(product.Id);
        body["ingredients"]!.AsArray().Add(new JsonObject { ["foodProductId"] = removedProduct.Id.ToString(), ["weightGrams"] = 50m });

        using var create = await client.PostAsJsonAsync("/api/recipes", body, ct);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var before = await create.Content.ReadFromJsonAsync<RecipeResponse>(ct);
        Assert.NotNull(before);

        var kept = Assert.Single(before.Ingredients, i => i.FoodProductId == product.Id);
        var removed = Assert.Single(before.Ingredients, i => i.FoodProductId == removedProduct.Id);
        var request = new UpdateRecipeRequest("  Исправленный рецепт  ", 700m, new[]
        {
            new UpdateRecipeIngredientRequest(product.Id, 200m, kept.Id),
            new UpdateRecipeIngredientRequest(newProduct.Id, 150m)
        });

        var updated = await PutRecipeAsync(client, before.Id, request);
        Assert.Equal(before.Id, updated.Id);
        Assert.Equal("Исправленный рецепт", updated.Name);
        Assert.Equal(700m, updated.FinishedWeightGrams);
        Assert.False(updated.IsArchived);
        Assert.Equal(2, updated.Ingredients.Count);
        Assert.Equal(kept with { WeightGrams = 200m }, Assert.Single(updated.Ingredients, i => i.Id == kept.Id));

        var added = Assert.Single(updated.Ingredients, i => i.FoodProductId == newProduct.Id);
        Assert.NotEqual(Guid.Empty, added.Id);
        Assert.NotEqual(removed.Id, added.Id);
        Assert.Equal(150m, added.WeightGrams);
        Assert.Equal(newProduct.Name, added.ProductNameSnapshot);
        Assert.Equal(newProduct.CarbsPer100Grams, added.CarbsPer100GramsSnapshot);

        await AssertSameRecipeAsync(client, updated);

        var repeat = new UpdateRecipeRequest(updated.Name, updated.FinishedWeightGrams,
            updated.Ingredients.Select(i => new UpdateRecipeIngredientRequest(i.FoodProductId, i.WeightGrams, i.Id)).ToArray());
        var repeated = await PutRecipeAsync(client, before.Id, repeat);
        Assert.Equal(updated.Ingredients.ToArray(), repeated.Ingredients.ToArray());

        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var saved = await db.Recipes.AsNoTracking().Include(r => r.Ingredients).SingleAsync(r => r.Id == before.Id, ct);
        Assert.Equal(account.UserId, saved.UserId);
        Assert.Equal(updated.Ingredients.Select(i => i.Id).OrderBy(id => id), saved.Ingredients.Select(i => i.Id).OrderBy(id => id));
        Assert.False(await db.RecipeIngredients.AnyAsync(i => i.Id == removed.Id, ct));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Update_UsesSavedSnapshotAfterProductEditAndArchive(bool changeWeight)
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var product = await SeedProductAsync(account.UserId);
        var before = await CreateAsync(client, product.Id);
        var row = Assert.Single(before.Ingredients);

        await using (var scope = _fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var source = await db.FoodProducts.SingleAsync(p => p.Id == product.Id, TestContext.Current.CancellationToken);
            source.Name = "Изменённый каталог";
            source.CarbsPer100Grams = 99m;
            source.IsArchived = true;
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var weight = changeWeight ? 200m : row.WeightGrams;
        var updated = await PutRecipeAsync(client, before.Id, new UpdateRecipeRequest("Новое название", 600m,
            new[] { new UpdateRecipeIngredientRequest(product.Id, weight, row.Id) }));

        Assert.Equal(row with { WeightGrams = weight }, Assert.Single(updated.Ingredients));

        await AssertSameRecipeAsync(client, updated);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("other-recipe")]
    [InlineData("duplicate")]
    public async Task Update_InvalidIngredientId_PreservesBothRecipes(string scenario)
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var product = await SeedProductAsync(account.UserId);
        var before = await CreateAsync(client, product.Id);
        var other = await CreateAsync(client, product.Id);
        var kept = Assert.Single(before.Ingredients);
        var invalidId = scenario == "unknown" ? Guid.NewGuid() : scenario == "duplicate" ? kept.Id : other.Ingredients.Single().Id;
        var request = new UpdateRecipeRequest("Не сохранять", 900m, new[]
        {
            new UpdateRecipeIngredientRequest(product.Id, 200m, kept.Id),
            new UpdateRecipeIngredientRequest(product.Id, 50m, invalidId)
        });

        using var response = await client.PutAsJsonAsync($"/api/recipes/{before.Id}", request, TestContext.Current.CancellationToken);
        await ExpectProblemAsync(response, "ingredients[1].id");
        await AssertSameRecipeAsync(client, before);
        await AssertSameRecipeAsync(client, other);
    }

    [Fact]
    public async Task Update_CannotReplaceProductOfExistingIngredient()
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var product = await SeedProductAsync(account.UserId);
        var replacement = await SeedProductAsync(account.UserId);
        var before = await CreateAsync(client, product.Id);
        var request = new UpdateRecipeRequest("Не сохранять", 900m,
            new[] { new UpdateRecipeIngredientRequest(replacement.Id, 200m, before.Ingredients.Single().Id) });

        using var response = await client.PutAsJsonAsync($"/api/recipes/{before.Id}", request, TestContext.Current.CancellationToken);
        await ExpectProblemAsync(response, "ingredients[0].foodProductId");
        await AssertSameRecipeAsync(client, before);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("foreign")]
    [InlineData("archived")]
    public async Task Update_UnavailableLastProduct_DoesNotSaveEarlierChanges(string scenario)
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var other = await RegisterAsync();
        using var otherClient = other.Client;
        var product = await SeedProductAsync(account.UserId);
        var available = await SeedProductAsync(null);
        var before = await CreateAsync(client, product.Id);
        var badId = scenario == "missing" ? Guid.NewGuid() : (await SeedProductAsync(scenario == "foreign" ? other.UserId : account.UserId, scenario == "archived")).Id;
        var request = new UpdateRecipeRequest("Не сохранять", 900m, new[]
        {
            new UpdateRecipeIngredientRequest(product.Id, 200m, before.Ingredients.Single().Id),
            new UpdateRecipeIngredientRequest(available.Id, 100m),
            new UpdateRecipeIngredientRequest(badId, 100m)
        });

        using var response = await client.PutAsJsonAsync($"/api/recipes/{before.Id}", request, TestContext.Current.CancellationToken);
        await ExpectProblemAsync(response, "ingredients[2].foodProductId");
        await AssertSameRecipeAsync(client, before);

        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(before.Ingredients.Select(i => i.Id), await db.RecipeIngredients.Where(i => i.RecipeId == before.Id).Select(i => i.Id).ToArrayAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Update_ForeignAndMissingRecipes_Return404()
    {
        var owner = await RegisterAsync();
        using var ownerClient = owner.Client;
        var other = await RegisterAsync();
        using var otherClient = other.Client;
        var product = await SeedProductAsync(null);
        var before = await CreateAsync(ownerClient, product.Id);

        foreach (var id in new[] { before.Id, Guid.NewGuid() })
        {
            using var response = await otherClient.PutAsJsonAsync($"/api/recipes/{id}", Body(product.Id), TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        await AssertSameRecipeAsync(ownerClient, before);
    }

    private static async Task<RecipeResponse> PutRecipeAsync(HttpClient client, Guid id, UpdateRecipeRequest request)
    {
        using var response = await client.PutAsJsonAsync($"/api/recipes/{id}", request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var recipe = await response.Content.ReadFromJsonAsync<RecipeResponse>(TestContext.Current.CancellationToken);
        Assert.NotNull(recipe);

        return recipe;
    }

    private static async Task AssertSameRecipeAsync(HttpClient client, RecipeResponse expected)
    {
        var actual = await client.GetFromJsonAsync<RecipeResponse>($"/api/recipes/{expected.Id}", TestContext.Current.CancellationToken);
        Assert.NotNull(actual);
        Assert.Equal(expected.Id, actual.Id);
        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.FinishedWeightGrams, actual.FinishedWeightGrams);
        Assert.Equal(expected.IsArchived, actual.IsArchived);
        Assert.Equal(expected.Ingredients.OrderBy(i => i.Id).ToArray(), actual.Ingredients.OrderBy(i => i.Id).ToArray());
    }

    [Fact]
    public async Task Update_FullHttpScenario_PreservesSnapshotsAndRejectsInvalidChanges()
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var ct = TestContext.Current.CancellationToken;

        async Task<Guid> CreateProduct(string name, decimal carbs)
        {
            using var response = await client.PostAsJsonAsync("/api/food-products", new { name, carbsPer100Grams = carbs }, ct);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var product = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            return product.GetProperty("id").GetGuid();
        }

        var productA = await CreateProduct("Тестовый продукт A", 10m);
        var productB = await CreateProduct("Тестовый продукт B", 20m);
        var productC = await CreateProduct("Тестовый продукт C", 30m);
        var creation = new CreateRecipeRequest("Проверка редактирования рецепта", 500m, new[]
        {
            new CreateRecipeIngredientRequest(productA, 100m),
            new CreateRecipeIngredientRequest(productB, 200m)
        });

        using var createdResponse = await client.PostAsJsonAsync("/api/recipes", creation, ct);
        Assert.Equal(HttpStatusCode.Created, createdResponse.StatusCode);

        var created = await createdResponse.Content.ReadFromJsonAsync<RecipeResponse>(ct);
        Assert.NotNull(created);

        await AssertSameRecipeAsync(client, created);

        var ingredientA = Assert.Single(created.Ingredients, i => i.FoodProductId == productA);
        var ingredientB = Assert.Single(created.Ingredients, i => i.FoodProductId == productB);

        var update = new UpdateRecipeRequest("Обновлённый тестовый рецепт", 600m, new[]
        {
            new UpdateRecipeIngredientRequest(productA, 150m, ingredientA.Id),
            new UpdateRecipeIngredientRequest(productC, 250m)
        });

        var updated = await PutRecipeAsync(client, created.Id, update);
        Assert.Equal("Обновлённый тестовый рецепт", updated.Name);
        Assert.Equal(600m, updated.FinishedWeightGrams);
        Assert.Equal(2, updated.Ingredients.Count);
        Assert.Equal(ingredientA with { WeightGrams = 150m }, Assert.Single(updated.Ingredients, i => i.Id == ingredientA.Id));
        Assert.DoesNotContain(updated.Ingredients, i => i.Id == ingredientB.Id || i.FoodProductId == productB);

        var ingredientC = Assert.Single(updated.Ingredients, i => i.FoodProductId == productC);
        Assert.NotEqual(Guid.Empty, ingredientC.Id);
        Assert.NotEqual(ingredientB.Id, ingredientC.Id);
        Assert.Equal(250m, ingredientC.WeightGrams);
        Assert.Equal("Тестовый продукт C", ingredientC.ProductNameSnapshot);
        Assert.Equal(30m, ingredientC.CarbsPer100GramsSnapshot);
        await AssertSameRecipeAsync(client, updated);

        using var catalogEdit = await client.PutAsJsonAsync($"/api/food-products/{productA}",
            new { name = "Изменённый продукт A", carbsPer100Grams = 99m }, ct);
        Assert.Equal(HttpStatusCode.OK, catalogEdit.StatusCode);

        var catalogProduct = await client.GetFromJsonAsync<JsonElement>($"/api/food-products/{productA}", ct);
        Assert.Equal(99m, catalogProduct.GetProperty("carbsPer100Grams").GetDecimal());

        var savedRequest = new UpdateRecipeRequest(updated.Name, 600m, new[]
        {
            new UpdateRecipeIngredientRequest(productA, 175m, ingredientA.Id),
            new UpdateRecipeIngredientRequest(productC, 250m, ingredientC.Id)
        });
        var saved = await PutRecipeAsync(client, created.Id, savedRequest);
        Assert.Equal(ingredientA with { WeightGrams = 175m }, Assert.Single(saved.Ingredients, i => i.Id == ingredientA.Id));
        await AssertSameRecipeAsync(client, saved);

        var unknownIdRequest = new UpdateRecipeRequest("Не должно сохраниться", 900m, new[]
        {
            new UpdateRecipeIngredientRequest(productA, 300m, ingredientA.Id),
            new UpdateRecipeIngredientRequest(productC, 250m, Guid.NewGuid())
        });
        using var invalidId = await client.PutAsJsonAsync($"/api/recipes/{created.Id}", unknownIdRequest, ct);
        await ExpectProblemAsync(invalidId, "ingredients[1].id");
        await AssertSameRecipeAsync(client, saved);

        var changedProductRequest = new UpdateRecipeRequest("Не должно сохраниться", 900m, new[]
        {
            new UpdateRecipeIngredientRequest(productB, 300m, ingredientA.Id),
            new UpdateRecipeIngredientRequest(productC, 250m, ingredientC.Id)
        });
        using var invalidProduct = await client.PutAsJsonAsync($"/api/recipes/{created.Id}", changedProductRequest, ct);
        await ExpectProblemAsync(invalidProduct, "ingredients[0].foodProductId");
        await AssertSameRecipeAsync(client, saved);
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
                userName = "recipe" + suffix,
                email = $"recipe{suffix}@example.com",
                password = "Test!" + Guid.NewGuid().ToString("N")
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
            Assert.Contains(problem.Errors.Keys, key => key.Equals(field, StringComparison.OrdinalIgnoreCase)
                             || key.EndsWith("." + field, StringComparison.OrdinalIgnoreCase));
    }

    private static JsonObject Body(Guid productId) => JsonSerializer.SerializeToNode(new
    {
        name = "  Тестовый рецепт  ",
        finishedWeightGrams = 500.25m,
        ingredients = new[] { new { foodProductId = productId, weightGrams = 123.45m } }
    })!.AsObject();
}
