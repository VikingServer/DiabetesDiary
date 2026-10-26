using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using DiabetesDiary.Api.Dtos.Auth;
using DiabetesDiary.Dtos.FoodProducts;
using Xunit;
using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DiabetesDiary.IntegrationTests;

public sealed class FoodProductsApiTests : IClassFixture<ApiFixture>
{
    private readonly ApiFixture _fixture;

    public FoodProductsApiTests(ApiFixture fixture)
    {
        _fixture = fixture;
    }

    public static TheoryData<string, string?> InvalidBodies => new()
    {
        { Json(new { name = "Ошибка" }), null },
        { Json(new { carbsPer100Grams = 10m }), null },

        { Json(new { name = "Ошибка", carbsPer100Grams = 10m, ownerId = (Guid?)null }), null },
        { Json(new { name = "Ошибка", carbsPer100Grams = 10m, isArchived = false }), null },
        { Json(new { name = "Ошибка", carbsPer100Grams = 10m, unknown = 1 }), null },

        { Json(new { name = "   ", carbsPer100Grams = 10m }), "name" },
        { Json(new { name = "Ошибка", carbsPer100Grams = 101m }), "carbsPer100Grams" },
        { Json(new { name = "Ошибка", carbsPer100Grams = 12.34567m }), "carbsPer100Grams" }
    };

    [Theory]
    [MemberData(nameof(InvalidBodies))]
    public async Task InvalidBody_Returns400AndDoesNotChangeData(string json, string? expectedField)
    {
        var account = await RegisterUserAsync();
        using var client = account.Client;
        var ct = TestContext.Current.CancellationToken;

        var product = await CreateProductAsync(client, $"invalid-{Guid.NewGuid():N}");
        var path = $"/api/food-products/{product.Id}";

        using (var content = new StringContent(json, Encoding.UTF8, "application/json"))
        using (var response = await client.PostAsync("/api/food-products", content, ct))
        {
            await ExpectValidationProblemAsync(response, expectedField);
        }

        using (var content = new StringContent(json, Encoding.UTF8, "application/json"))
        using (var response = await client.PutAsync(path, content, ct))
        {
            await ExpectValidationProblemAsync(response, expectedField);
        }

        // Ошибочный PUT не меняет существующую запись.
        var saved = await client.GetFromJsonAsync<FoodProductResponse>(path, ct);
        Assert.Equal(product, saved);

        // Ошибочный POST не создаёт дополнительную запись.
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var count = await db.FoodProducts.CountAsync(p => p.OwnerId == account.UserId, ct);
        Assert.Equal(1, count);
    }

    [Theory]
    [InlineData("skip=-1", "skip")]
    [InlineData("take=0", "take")]
    [InlineData("take=101", "take")]
    [InlineData("take=abc", "take")]
    [InlineData("includeArchived=abc", "includeArchived")]
    public async Task InvalidQuery_Returns400(string query, string expectedField)
    {
        var account = await RegisterUserAsync();
        using var client = account.Client;
        var ct = TestContext.Current.CancellationToken;

        using var response = await client.GetAsync("/api/food-products?" + query, ct);

        await ExpectValidationProblemAsync(response, expectedField);
    }

    [Fact]
    public async Task SearchAndPagination_ReturnMatchingProducts()
    {
        var account = await RegisterUserAsync();
        using var client = account.Client;
        var ct = TestContext.Current.CancellationToken;
        var prefix = $"query-{Guid.NewGuid():N}-";

        var first = await CreateProductAsync(client, prefix + "MiXeD%_\\-A");
        var second = await CreateProductAsync(client, prefix + "MiXeD%_\\-B");
        var third = await CreateProductAsync(client, prefix + "MiXeD%_\\-C");
        await CreateProductAsync(client, prefix + "MiXeDXYZ-D");

        var search = Uri.EscapeDataString("  " + prefix + "mixed%_\\  ");
        var path = $"/api/food-products?search={search}";

        var page = await client.GetFromJsonAsync<FoodProductListResponse>(path + "&skip=1&take=1", ct);

        Assert.NotNull(page);
        Assert.Equal(3, page.TotalCount);
        Assert.Equal(1, page.Skip);
        Assert.Equal(1, page.Take);
        Assert.Equal(second, Assert.Single(page.Items));

        var all = await client.GetFromJsonAsync<FoodProductListResponse>(path + "&take=100", ct);

        Assert.NotNull(all);
        Assert.Equal(3, all.TotalCount);
        Assert.Equal(new[] { first.Id, second.Id, third.Id }, all.Items.Select(p => p.Id).ToArray());

        var emptyPage = await client.GetFromJsonAsync<FoodProductListResponse>(path + "&skip=100&take=1", ct);

        Assert.NotNull(emptyPage);
        Assert.Equal(3, emptyPage.TotalCount);
        Assert.Empty(emptyPage.Items);
    }

    private static string Json(object value) => JsonSerializer.Serialize(value);

    private static async Task ExpectValidationProblemAsync(HttpResponseMessage response, string? expectedField = null)
    {
        await ExpectStatusAsync(response, HttpStatusCode.BadRequest);

        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(
            TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.Equal(400, problem.Status);
        Assert.NotEmpty(problem.Errors);

        if (expectedField is not null)
        {
            Assert.Contains(problem.Errors.Keys, key =>
                string.Equals(key, expectedField, StringComparison.OrdinalIgnoreCase) ||
                key.EndsWith("." + expectedField, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Theory]
    [InlineData("GET", "")]
    [InlineData("GET", "/{id}")]
    [InlineData("POST", "")]
    [InlineData("PUT", "/{id}")]
    [InlineData("POST", "/{id}/archive")]
    public async Task WithoutAuthentication_Returns401(string method, string suffix)
    {
        using var client = _fixture.CreateClient();
        var ct = TestContext.Current.CancellationToken;
        var path = "/api/food-products" + suffix.Replace("{id}", Guid.NewGuid().ToString());

        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        if (method == "PUT" || (method == "POST" && suffix == ""))
            request.Content = JsonContent.Create(new CreateFoodProductRequest("Тестовый продукт", 10m));

        using var response = await client.SendAsync(request, ct);

        await ExpectStatusAsync(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Product_CanBeCreatedReadUpdatedAndArchived()
    {
        var account = await RegisterUserAsync();
        using var client = account.Client;
        var ct = TestContext.Current.CancellationToken;
        var name = $"api-{Guid.NewGuid():N}";

        // Создание.
        using var createdResponse = await client.PostAsJsonAsync(
            "/api/food-products",
            new CreateFoodProductRequest(name, 12.3456m, "Тестовый источник"),
            ct);

        await ExpectStatusAsync(createdResponse, HttpStatusCode.Created);

        var created = await createdResponse.Content.ReadFromJsonAsync<FoodProductResponse>(ct);

        Assert.NotNull(created);
        Assert.NotEqual(Guid.Empty, created.Id);
        Assert.Equal((Guid?)account.UserId, created.OwnerId);
        Assert.Equal(name, created.Name);
        Assert.Equal(12.3456m, created.CarbsPer100Grams);
        Assert.Equal("Тестовый источник", created.Source);
        Assert.False(created.IsArchived);

        // Ссылка Location действительно позволяет прочитать продукт.
        Assert.NotNull(createdResponse.Headers.Location);

        using var readResponse = await client.GetAsync(createdResponse.Headers.Location, ct);

        await ExpectStatusAsync(readResponse, HttpStatusCode.OK);

        var read = await readResponse.Content.ReadFromJsonAsync<FoodProductResponse>(ct);

        Assert.Equal(created, read);

        var path = $"/api/food-products/{created.Id}";

        // Изменение и очистка источника.
        using var updatedResponse = await client.PutAsJsonAsync(path, new UpdateFoodProductRequest(name + "-updated", 25.4321m), ct);

        await ExpectStatusAsync(updatedResponse, HttpStatusCode.OK);

        var updated = await updatedResponse.Content.ReadFromJsonAsync<FoodProductResponse>(ct);

        Assert.NotNull(updated);
        Assert.Equal(created.Id, updated.Id);
        Assert.Equal(name + "-updated", updated.Name);
        Assert.Equal(25.4321m, updated.CarbsPer100Grams);
        Assert.Null(updated.Source);
        Assert.Equal(created.OwnerId, updated.OwnerId);
        Assert.False(updated.IsArchived);

        // Изменения сохранены и видны в отдельном HTTP-запросе.
        var saved = await client.GetFromJsonAsync<FoodProductResponse>(path, ct);
        Assert.Equal(updated, saved);

        var listPath = $"/api/food-products?search={name}";

        var active = await client.GetFromJsonAsync<FoodProductListResponse>(listPath, ct);

        Assert.NotNull(active);
        Assert.Equal(1, active.TotalCount);
        Assert.Equal(updated, Assert.Single(active.Items));

        // Первое и повторное архивирование успешны.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var archiveResponse = await client.PostAsync(path + "/archive", null, ct);

            await ExpectStatusAsync(archiveResponse, HttpStatusCode.NoContent);
        }

        var archived = await client.GetFromJsonAsync<FoodProductResponse>(path, ct);

        Assert.NotNull(archived);
        Assert.True(archived.IsArchived);

        // По умолчанию архивный продукт скрыт из списка.
        var hidden = await client.GetFromJsonAsync<FoodProductListResponse>(listPath, ct);

        Assert.NotNull(hidden);
        Assert.Equal(0, hidden.TotalCount);
        Assert.Empty(hidden.Items);

        // При явном включении архивных он возвращается.
        var included = await client.GetFromJsonAsync<FoodProductListResponse>(listPath + "&includeArchived=true", ct);

        Assert.NotNull(included);
        Assert.Equal(1, included.TotalCount);
        Assert.Equal(archived, Assert.Single(included.Items));
    }

    private async Task<(HttpClient Client, Guid UserId)> RegisterUserAsync()
    {
        var client = _fixture.CreateClient();
        var suffix = Guid.NewGuid().ToString("N");
        var ct = TestContext.Current.CancellationToken;

        using var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new
            {
                userName = $"user{suffix}",
                email = $"user{suffix}@example.com",
                password = "TestPassword123!"
            },
            ct);

        await ExpectStatusAsync(response, HttpStatusCode.OK);

        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(ct);

        Assert.NotNull(auth);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);

        return (client, auth.UserId);
    }

    private static async Task ExpectStatusAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.True(response.StatusCode == expected, $"Ожидался HTTP {(int)expected}, получен {(int)response.StatusCode}.\n{body}");
    }

    [Fact]
    public async Task OtherUsersProduct_IsHiddenAndCannotBeChanged()
    {
        var owner = await RegisterUserAsync();
        using var ownerClient = owner.Client;

        var other = await RegisterUserAsync();
        using var otherClient = other.Client;

        var ct = TestContext.Current.CancellationToken;
        var name = $"private-{Guid.NewGuid():N}";

        var product = await CreateProductAsync(ownerClient, name);

        // Проверяем чужой и несуществующий идентификаторы.
        foreach (var id in new[] { product.Id, Guid.NewGuid() })
        {
            var path = $"/api/food-products/{id}";

            using var readResponse = await otherClient.GetAsync(path, ct);
            await ExpectStatusAsync(readResponse, HttpStatusCode.NotFound);

            using var updateResponse = await otherClient.PutAsJsonAsync(path, new UpdateFoodProductRequest("Попытка изменения", 99m), ct);

            await ExpectStatusAsync(updateResponse, HttpStatusCode.NotFound);

            using var archiveResponse = await otherClient.PostAsync(path + "/archive", null, ct);

            await ExpectStatusAsync(archiveResponse, HttpStatusCode.NotFound);
        }

        // Даже включение архивных не открывает чужие продукты.
        foreach (var includeArchived in new[] { false, true })
        {
            var list = await otherClient.GetFromJsonAsync<FoodProductListResponse>(
                $"/api/food-products?search={name}&includeArchived={includeArchived}",
                ct);

            Assert.NotNull(list);
            Assert.Equal(0, list.TotalCount);
            Assert.Empty(list.Items);
        }

        // Неудачные обращения не изменили продукт владельца.
        var saved = await ownerClient.GetFromJsonAsync<FoodProductResponse>($"/api/food-products/{product.Id}", ct);

        Assert.Equal(product, saved);
    }

    [Fact]
    public async Task CommonProduct_CanBeReadButCannotBeChanged()
    {
        var account = await RegisterUserAsync();
        using var client = account.Client;
        var ct = TestContext.Current.CancellationToken;

        var product = new FoodProduct
        {
            Id = Guid.NewGuid(),
            Name = $"common-{Guid.NewGuid():N}",
            CarbsPer100Grams = 12.3456m,
            Source = "Вымышленные тестовые данные"
        };

        await using (var scope = _fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            db.FoodProducts.Add(product);
            await db.SaveChangesAsync(ct);
        }

        var path = $"/api/food-products/{product.Id}";

        using var readResponse = await client.GetAsync(path, ct);
        await ExpectStatusAsync(readResponse, HttpStatusCode.OK);

        var read = await readResponse.Content.ReadFromJsonAsync<FoodProductResponse>(ct);

        Assert.NotNull(read);
        Assert.Equal(product.Id, read.Id);
        Assert.Equal(product.Name, read.Name);
        Assert.Equal(product.CarbsPer100Grams, read.CarbsPer100Grams);
        Assert.Equal(product.Source, read.Source);
        Assert.Null(read.OwnerId);
        Assert.False(read.IsArchived);

        var list = await client.GetFromJsonAsync<FoodProductListResponse>($"/api/food-products?search={product.Name}", ct);

        Assert.NotNull(list);
        Assert.Equal(1, list.TotalCount);
        Assert.Equal(read, Assert.Single(list.Items));

        using var updateResponse = await client.PutAsJsonAsync(path, new UpdateFoodProductRequest("Попытка изменения", 99m), ct);

        await ExpectStatusAsync(updateResponse, HttpStatusCode.NotFound);

        using var archiveResponse = await client.PostAsync(path + "/archive", null, ct);

        await ExpectStatusAsync(archiveResponse, HttpStatusCode.NotFound);

        var saved = await client.GetFromJsonAsync<FoodProductResponse>(path, ct);

        Assert.Equal(read, saved);
    }

    private static async Task<FoodProductResponse> CreateProductAsync(HttpClient client, string name)
    {
        var ct = TestContext.Current.CancellationToken;

        using var response = await client.PostAsJsonAsync("/api/food-products", new CreateFoodProductRequest(name, 10m), ct);

        await ExpectStatusAsync(response, HttpStatusCode.Created);

        var product = await response.Content.ReadFromJsonAsync<FoodProductResponse>(ct);

        Assert.NotNull(product);

        return product;
    }
}
