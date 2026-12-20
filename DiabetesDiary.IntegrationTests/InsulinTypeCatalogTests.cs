using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DiabetesDiary.Api.Dtos.Auth;
using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Enums;
using DiabetesDiary.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class InsulinTypeCatalogTests(ApiFixture fixture) : IClassFixture<ApiFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(InsulinKind.Bolus)]
    [InlineData(InsulinKind.Basal)]
    public async Task Catalog_FilterByKind_ReturnsOnlyRequestedCategory(InsulinKind kind)
    {
        var seeded = await SeedCatalogAsync();
        using var client = await RegisterAsync();

        var types = await client.GetFromJsonAsync<JsonElement[]>($"/api/insulin-types?kind={kind}", Ct);

        Assert.NotNull(types);
        var expected = Assert.Single(seeded, type => type.Kind == kind);
        var other = Assert.Single(seeded, type => type.Kind != kind);
        var actual = Assert.Single(types, type => type.GetProperty("id").GetInt32() == expected.Id);
        Assert.Equal(expected.Name, actual.GetProperty("name").GetString());
        Assert.All(types, type => Assert.Equal(kind.ToString(), type.GetProperty("kind").GetString()));
        Assert.DoesNotContain(types, type => type.GetProperty("id").GetInt32() == other.Id);
    }

    [Theory]
    [InlineData("Unknown")]
    [InlineData("99")]
    [InlineData("Correction")]
    public async Task Catalog_InvalidKind_ReturnsValidationProblem(string kind)
    {
        using var client = await RegisterAsync();
        using var response = await client.GetAsync($"/api/insulin-types?kind={kind}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(Ct);
        Assert.NotNull(problem);
        Assert.Equal(400, problem.Status);
        Assert.Contains(problem.Errors.Keys, field => field.Equals("kind", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Catalog_ReturnsSeededNamesAndKinds()
    {
        var seeded = await SeedCatalogAsync();
        using var client = await RegisterAsync();
        var types = await client.GetFromJsonAsync<JsonElement[]>("/api/insulin-types", Ct);
        Assert.NotNull(types);

        foreach (var expected in seeded)
        {
            var actual = Assert.Single(types, type => type.GetProperty("id").GetInt32() == expected.Id);
            Assert.Equal(expected.Name, actual.GetProperty("name").GetString());
            Assert.Equal(expected.Kind.ToString(), actual.GetProperty("kind").GetString());
        }
    }

    [Fact]
    public async Task Catalog_IsShared_WhileDosesRemainPrivate()
    {
        var seeded = await SeedCatalogAsync();
        using var first = await RegisterAsync();
        using var second = await RegisterAsync();
        var firstTypes = await first.GetFromJsonAsync<JsonElement[]>("/api/insulin-types", Ct);
        var secondTypes = await second.GetFromJsonAsync<JsonElement[]>("/api/insulin-types", Ct);
        Assert.NotNull(firstTypes);
        Assert.NotNull(secondTypes);
        Assert.Equal(firstTypes.Select(t => t.ToString()), secondTypes.Select(t => t.ToString()));

        // Справочник общий для всех пользователей; другие тесты могут добавлять свои записи.
        foreach (var type in seeded)
        {
            var typeId = type.Id;
            var kind = type.Kind.ToString();
            Assert.Contains(firstTypes, row => row.GetProperty("id").GetInt32() == typeId);
            Assert.Contains(secondTypes, row => row.GetProperty("id").GetInt32() == typeId);
            var body = new { insulinTypeId = typeId, doseKind = kind, units = 1m, dateTime = "2026-11-16T12:30Z" };
            using var firstCreated = await first.PostAsJsonAsync("/api/insulin-doses", body, Ct);
            using var secondCreated = await second.PostAsJsonAsync("/api/insulin-doses", body, Ct);
            Assert.Equal(HttpStatusCode.Created, firstCreated.StatusCode);
            Assert.Equal(HttpStatusCode.Created, secondCreated.StatusCode);
            var firstDose = await firstCreated.Content.ReadFromJsonAsync<JsonElement>(Ct);
            var secondDose = await secondCreated.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal(typeId, firstDose.GetProperty("insulinTypeId").GetInt32());
            Assert.Equal(typeId, secondDose.GetProperty("insulinTypeId").GetInt32());
            Assert.NotEqual(firstDose.GetProperty("id").GetGuid(), secondDose.GetProperty("id").GetGuid());
            using var foreign = await second.GetAsync(firstCreated.Headers.Location, Ct);
            Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
            using var reverseForeign = await first.GetAsync(secondCreated.Headers.Location, Ct);
            Assert.Equal(HttpStatusCode.NotFound, reverseForeign.StatusCode);
        }
    }

    private async Task<InsulinType[]> SeedCatalogAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N");
        var types = new[]
        {
            new InsulinType { Name = $"Тестовый болюсный {suffix}", Kind = InsulinKind.Bolus },
            new InsulinType { Name = $"Тестовый базальный {suffix}", Kind = InsulinKind.Basal }
        };
        db.InsulinTypes.AddRange(types);
        await db.SaveChangesAsync(Ct);
        return types;
    }

    private async Task<HttpClient> RegisterAsync()
    {
        var client = fixture.CreateClient();
        try
        {
            var suffix = Guid.NewGuid().ToString("N");
            using var response = await client.PostAsJsonAsync("/api/auth/register", new
            {
                userName = "catalog" + suffix,
                email = $"catalog{suffix}@example.com",
                password = "Test!" + Guid.NewGuid().ToString("N")
            }, Ct);
            response.EnsureSuccessStatusCode();
            var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(Ct);
            Assert.NotNull(auth);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }
}
