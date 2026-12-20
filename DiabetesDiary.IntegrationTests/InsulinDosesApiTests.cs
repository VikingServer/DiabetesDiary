using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DiabetesDiary.Api.Dtos.Auth;
using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Enums;
using DiabetesDiary.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class InsulinDosesApiTests(ApiFixture fixture) : IClassFixture<ApiFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("GET", "/api/insulin-doses")]
    [InlineData("GET", "/api/insulin-doses/{id}")]
    [InlineData("POST", "/api/insulin-doses")]
    [InlineData("PUT", "/api/insulin-doses/{id}")]
    [InlineData("DELETE", "/api/insulin-doses/{id}")]
    [InlineData("GET", "/api/insulin-types")]
    public async Task WithoutAuthentication_Returns401(string method, string path)
    {
        using var client = fixture.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), path.Replace("{id}", Guid.NewGuid().ToString()));
        if (method is "POST" or "PUT")
            request.Content = JsonContent.Create(Body(1));
        using var response = await client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Dose_CanBeCreatedReadUpdatedAndDeleted()
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var typeId = await SeedTypeAsync();
        var mealId = await SeedMealAsync(account.UserId);
        var created = await CreateAsync(client, Body(typeId, mealId: mealId));
        var id = created.GetProperty("id").GetGuid();
        Assert.Equal("2026-11-03T12:30Z", created.GetProperty("dateTime").GetString());
        Assert.Equal("Bolus", created.GetProperty("doseKind").GetString());
        Assert.Equal(2.5m, created.GetProperty("units").GetDecimal());
        Assert.Equal(mealId, created.GetProperty("mealId").GetGuid());
        var read = await client.GetFromJsonAsync<JsonElement>($"/api/insulin-doses/{id}", Ct);
        Assert.Equal(created.ToString(), read.ToString());
        var types = await client.GetFromJsonAsync<JsonElement[]>("/api/insulin-types", Ct);
        Assert.Contains(types!, t => t.GetProperty("id").GetInt32() == typeId);

        var replacementTypeId = await SeedTypeAsync();
        using var updated = await client.PutAsJsonAsync($"/api/insulin-doses/{id}", Body(replacementTypeId, 0.1m, "Correction"), Ct);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var result = await updated.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(0.1m, result.GetProperty("units").GetDecimal());
        Assert.Equal("Correction", result.GetProperty("doseKind").GetString());
        Assert.Equal(JsonValueKind.Null, result.GetProperty("mealId").ValueKind);
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var saved = await db.InsulinDoses.AsNoTracking().SingleAsync(d => d.Id == id, Ct);
            Assert.Equal(account.UserId, saved.UserId);
            Assert.Equal(replacementTypeId, saved.InsulinTypeId);
            Assert.Equal(0.1m, saved.Units);
            Assert.Null(saved.MealId);
        }
        using var deleted = await client.DeleteAsync($"/api/insulin-doses/{id}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using var missing = await client.GetAsync($"/api/insulin-doses/{id}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task ForeignAndMissingDoses_Return404_AndDoNotChangeOwnerData()
    {
        var owner = await RegisterAsync();
        using var ownerClient = owner.Client;
        var other = await RegisterAsync();
        using var otherClient = other.Client;
        var typeId = await SeedTypeAsync();
        var created = await CreateAsync(ownerClient, Body(typeId));
        var id = created.GetProperty("id").GetGuid();
        foreach (var target in new[] { id, Guid.NewGuid() })
        {
            using var get = await otherClient.GetAsync($"/api/insulin-doses/{target}", Ct);
            using var put = await otherClient.PutAsJsonAsync($"/api/insulin-doses/{target}", Body(typeId, 4m), Ct);
            using var delete = await otherClient.DeleteAsync($"/api/insulin-doses/{target}", Ct);
            Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
        }
        Assert.Empty((await otherClient.GetFromJsonAsync<JsonElement[]>("/api/insulin-doses", Ct))!);
        var saved = await ownerClient.GetFromJsonAsync<JsonElement>($"/api/insulin-doses/{id}", Ct);
        Assert.Equal(created.ToString(), saved.ToString());
    }

    [Theory]
    [InlineData("units", "0")]
    [InlineData("units", "-1")]
    [InlineData("units", "1000")]
    [InlineData("units", "0.01")]
    [InlineData("doseKind", "99")]
    [InlineData("insulinTypeId", "0")]
    [InlineData("dateTime", "missing")]
    [InlineData("dateTime", "no-zone")]
    public async Task InvalidBody_Returns400_AndUpdatePreservesDose(string field, string invalid)
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var typeId = await SeedTypeAsync();
        var created = await CreateAsync(client, Body(typeId));
        var id = created.GetProperty("id").GetGuid();
        var body = new Dictionary<string, object?>
        {
            ["insulinTypeId"] = typeId,
            ["doseKind"] = "Bolus",
            ["units"] = 2.5m,
            ["dateTime"] = "2026-11-03T12:30Z"
        };
        if (invalid == "missing") body.Remove(field);
        else if (invalid == "no-zone") body[field] = "2026-11-03T12:30";
        else body[field] = decimal.Parse(invalid, System.Globalization.CultureInfo.InvariantCulture);
        using var post = await client.PostAsJsonAsync("/api/insulin-doses", body, Ct);
        using var put = await client.PutAsJsonAsync($"/api/insulin-doses/{id}", body, Ct);
        await AssertProblemAsync(post, field);
        await AssertProblemAsync(put, field);
        var saved = await client.GetFromJsonAsync<JsonElement>($"/api/insulin-doses/{id}", Ct);
        Assert.Equal(created.ToString(), saved.ToString());
        Assert.Single((await client.GetFromJsonAsync<JsonElement[]>("/api/insulin-doses", Ct))!);
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    public async Task MissingDoseKind_Returns400_AndPreservesExistingDose(string method)
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var typeId = await SeedTypeAsync();
        // Correction отличается от значения enum по умолчанию Bolus.
        var created = await CreateAsync(client, Body(typeId, 3.5m, "Correction"));
        var id = created.GetProperty("id").GetGuid();
        var body = new
        {
            insulinTypeId = typeId,
            units = 7m,
            dateTime = "2026-11-04T12:30Z",
            mealId = (Guid?)null
        };
        var path = method == "POST" ? "/api/insulin-doses" : $"/api/insulin-doses/{id}";
        using var request = new HttpRequestMessage(new HttpMethod(method), path) { Content = JsonContent.Create(body) };
        using var response = await client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(Ct);
        Assert.NotNull(problem);
        Assert.Equal(400, problem.Status);
        // JsonRequired сообщает об отсутствии поля через ошибку десериализации тела.
        Assert.Contains(problem.Errors.SelectMany(error => error.Value), message => message.Contains("doseKind", StringComparison.OrdinalIgnoreCase));

        var saved = await client.GetFromJsonAsync<JsonElement>($"/api/insulin-doses/{id}", Ct);
        Assert.Equal(created.ToString(), saved.ToString());
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dose = Assert.Single(await db.InsulinDoses.AsNoTracking().Where(d => d.UserId == account.UserId).ToListAsync(Ct));
        Assert.Equal(id, dose.Id);
        Assert.Equal(DoseKind.Correction, dose.DoseKind);
        Assert.Equal(3.5m, dose.Units);
    }

    [Theory]
    [InlineData("foreign-meal")]
    [InlineData("missing-meal")]
    [InlineData("missing-type")]
    public async Task InvalidReference_Returns400_AndUpdatePreservesDose(string scenario)
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var other = await RegisterAsync();
        using var otherClient = other.Client;
        var typeId = await SeedTypeAsync();
        var created = await CreateAsync(client, Body(typeId));
        var id = created.GetProperty("id").GetGuid();
        Guid? mealId = scenario == "foreign-meal" ? await SeedMealAsync(other.UserId)
            : scenario == "missing-meal" ? Guid.NewGuid() : null;
        var body = Body(scenario == "missing-type" ? int.MaxValue : typeId, 4m, mealId: mealId);
        using var post = await client.PostAsJsonAsync("/api/insulin-doses", body, Ct);
        using var put = await client.PutAsJsonAsync($"/api/insulin-doses/{id}", body, Ct);
        var field = scenario == "missing-type" ? "insulinTypeId" : "mealId";
        await AssertProblemAsync(post, field);
        await AssertProblemAsync(put, field);
        var saved = await client.GetFromJsonAsync<JsonElement>($"/api/insulin-doses/{id}", Ct);
        Assert.Equal(created.ToString(), saved.ToString());
        Assert.Single((await client.GetFromJsonAsync<JsonElement[]>("/api/insulin-doses", Ct))!);
    }

    [Fact]
    public async Task List_FiltersInclusiveUtcMinutes_AndSortsDescending()
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var typeId = await SeedTypeAsync();
        await CreateAsync(client, Body(typeId, dateTime: "2026-11-03T12:29Z"));
        var first = await CreateAsync(client, Body(typeId, 999.9m));
        var last = await CreateAsync(client, Body(typeId, dateTime: "2026-11-03T12:31Z"));
        await CreateAsync(client, Body(typeId, dateTime: "2026-11-03T12:32Z"));
        var list = await client.GetFromJsonAsync<JsonElement[]>(
            "/api/insulin-doses?from=2026-11-03T15:30:59%2B03:00&to=2026-11-03T12:31Z", Ct);
        Assert.Equal(new[] { last.GetProperty("id").GetGuid(), first.GetProperty("id").GetGuid() },
            list!.Select(d => d.GetProperty("id").GetGuid()));
    }

    [Theory]
    [InlineData("from=2026-11-04T12:30Z&to=2026-11-03T12:30Z", "from")]
    [InlineData("from=", "from")]
    [InlineData("to=2026-11-03T12:30", "to")]
    public async Task InvalidPeriod_Returns400(string query, string field)
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        using var response = await client.GetAsync("/api/insulin-doses?" + query, Ct);
        await AssertProblemAsync(response, field);
    }

    private static object Body(int typeId, decimal units = 2.5m, string doseKind = "Bolus", Guid? mealId = null,
        string dateTime = "2026-11-03T15:30:45+03:00") => new { insulinTypeId = typeId, doseKind, units, dateTime, mealId };

    private async Task<(HttpClient Client, Guid UserId)> RegisterAsync()
    {
        var client = fixture.CreateClient();
        try
        {
            var suffix = Guid.NewGuid().ToString("N");
            using var response = await client.PostAsJsonAsync("/api/auth/register", new
            {
                userName = "dose" + suffix,
                email = $"dose{suffix}@example.com",
                password = "Test!" + Guid.NewGuid().ToString("N")
            }, Ct);
            response.EnsureSuccessStatusCode();
            var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(Ct);
            Assert.NotNull(auth);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
            return (client, auth.UserId);
        }
        catch { client.Dispose(); throw; }
    }

    private async Task<int> SeedTypeAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var type = new InsulinType { Name = "Test-" + Guid.NewGuid().ToString("N"), Kind = InsulinKind.Bolus };
        db.InsulinTypes.Add(type);
        await db.SaveChangesAsync(Ct);
        return type.Id;
    }

    private async Task<Guid> SeedMealAsync(Guid userId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var meal = new Meal { Id = Guid.NewGuid(), UserId = userId, DateTime = new DateTime(2026, 11, 3, 12, 30, 0, DateTimeKind.Utc) };
        db.Meals.Add(meal);
        await db.SaveChangesAsync(Ct);
        return meal.Id;
    }

    private static async Task<JsonElement> CreateAsync(HttpClient client, object body)
    {
        using var response = await client.PostAsJsonAsync("/api/insulin-doses", body, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(Ct);
        Assert.NotNull(problem);
        Assert.Contains(problem.Errors.Keys, k => k.Equals(field, StringComparison.OrdinalIgnoreCase)
            || k.EndsWith("." + field, StringComparison.OrdinalIgnoreCase));
    }
}
