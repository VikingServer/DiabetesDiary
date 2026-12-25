using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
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

// Все записи и аккаунты создаются в отдельной контейнерной БД ApiFixture.
public sealed class MealsApiTests : IClassFixture<ApiFixture>
{
    private readonly ApiFixture _fixture;

    public MealsApiTests(ApiFixture fixture) => _fixture = fixture;

    [Theory]
    [InlineData("GET", "")]
    [InlineData("GET", "/{id}")]
    [InlineData("POST", "")]
    [InlineData("PUT", "/{id}")]
    [InlineData("DELETE", "/{id}")]
    public async Task WithoutAuthentication_Returns401(string method, string suffix)
    {
        using var client = _fixture.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), "/api/meals" + suffix.Replace("{id}", Guid.NewGuid().ToString()));
        if (method is "POST" or "PUT")
            request.Content = JsonContent.Create(Body(Manual()));

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        await ExpectStatusAsync(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ManualMeal_CanBeCreatedReadListedAndDeleted()
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var ct = TestContext.Current.CancellationToken;
        using var createdResponse = await client.PostAsJsonAsync("/api/meals", Body(Manual()), ct);
        await ExpectStatusAsync(createdResponse, HttpStatusCode.Created);
        var created = await createdResponse.Content.ReadFromJsonAsync<JsonElement>(ct);
        var id = created.GetProperty("id").GetGuid();

        Assert.NotEqual(Guid.Empty, id);
        Assert.Equal("2026-11-03T12:30Z", created.GetProperty("dateTime").GetString());
        Assert.Equal("Lunch", created.GetProperty("mealType").GetString());
        Assert.Equal("Тестовый обед", created.GetProperty("description").GetString());
        Assert.Equal(24m, created.GetProperty("carbsGrams").GetDecimal());
        Assert.Equal(12m, created.GetProperty("carbsGramsPerBreadUnit").GetDecimal());
        Assert.Equal(2m, created.GetProperty("breadUnits").GetDecimal());

        var item = Assert.Single(created.GetProperty("items").EnumerateArray());

        Assert.NotEqual(Guid.Empty, item.GetProperty("id").GetGuid());
        Assert.Equal("ManualCarbs", item.GetProperty("kind").GetString());
        Assert.Equal("Ручной ввод", item.GetProperty("nameSnapshot").GetString());
        Assert.Equal(24m, item.GetProperty("carbsGrams").GetDecimal());
        Assert.Equal(1, item.GetProperty("calculationVersion").GetInt32());

        foreach (var field in new[] { "foodProductId", "snapshotCreatedAt", "weightGrams", "carbsPer100GramsSnapshot" })
            Assert.Equal(JsonValueKind.Null, item.GetProperty(field).ValueKind);

        Assert.NotNull(createdResponse.Headers.Location);

        using var readResponse = await client.GetAsync(createdResponse.Headers.Location, ct);
        await ExpectStatusAsync(readResponse, HttpStatusCode.OK);
        var read = await readResponse.Content.ReadFromJsonAsync<JsonElement>(ct);
        AssertSameMeal(created, read);
        var list = await GetJsonAsync(client, "/api/meals");

        Assert.Equal(1, list.GetProperty("totalCount").GetInt32());
        Assert.Equal(id, Assert.Single(list.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());

        await using (var scope = _fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var saved = await db.Meals.AsNoTracking().Include(m => m.Items).SingleAsync(m => m.Id == id, ct);
            Assert.Equal(account.UserId, saved.UserId);
            Assert.Equal(saved.CarbsGrams, saved.Items.Sum(i => i.CarbsGrams));
            Assert.Equal(item.GetProperty("id").GetGuid(), Assert.Single(saved.Items).Id);
        }

        using var deleted = await client.DeleteAsync($"/api/meals/{id}", ct);
        await ExpectStatusAsync(deleted, HttpStatusCode.NoContent);

        Assert.Empty(await deleted.Content.ReadAsByteArrayAsync(ct));

        using var missing = await client.GetAsync($"/api/meals/{id}", ct);
        await ExpectStatusAsync(missing, HttpStatusCode.NotFound);
        using var repeated = await client.DeleteAsync($"/api/meals/{id}", ct);
        await ExpectStatusAsync(repeated, HttpStatusCode.NotFound);
        await using var check = _fixture.Factory.Services.CreateAsyncScope();
        var checkDb = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        Assert.False(await checkDb.Meals.AnyAsync(m => m.Id == id, ct));
        Assert.False(await checkDb.MealItems.AnyAsync(i => i.MealId == id, ct));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MixedMeal_PreservesSnapshotsAfterCatalogEditAndArchive(bool commonProduct)
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var product = await SeedProductAsync(commonProduct ? null : account.UserId);
        var before = DateTime.UtcNow;
        var created = await CreateAsync(client, Body(Product(product.Id), Manual(6m)));
        var after = DateTime.UtcNow;
        var id = created.GetProperty("id").GetGuid();

        Assert.Equal(36m, created.GetProperty("carbsGrams").GetDecimal());
        Assert.Equal(3m, created.GetProperty("breadUnits").GetDecimal());

        var item = Assert.Single(created.GetProperty("items").EnumerateArray(),
            i => i.GetProperty("kind").GetString() == "Product");

        Assert.Equal(product.Id, item.GetProperty("foodProductId").GetGuid());
        Assert.Equal(product.Name, item.GetProperty("nameSnapshot").GetString());
        Assert.Equal(150m, item.GetProperty("weightGrams").GetDecimal());
        Assert.Equal(20m, item.GetProperty("carbsPer100GramsSnapshot").GetDecimal());
        Assert.Equal(30m, item.GetProperty("carbsGrams").GetDecimal());
        Assert.Equal(1, item.GetProperty("calculationVersion").GetInt32());

        var snapshotText = item.GetProperty("snapshotCreatedAt").GetString();

        Assert.NotNull(snapshotText);

        var snapshot = DateTimeOffset.Parse(snapshotText, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(TimeSpan.Zero, snapshot.Offset);
        Assert.Equal(0L, snapshot.Ticks % TimeSpan.TicksPerMinute);
        Assert.InRange(snapshot.UtcDateTime, before.AddTicks(-(before.Ticks % TimeSpan.TicksPerMinute)), after);

        // Меняем источник в контейнерной БД; дневник читаем новым HTTP-запросом.
        await using (var scope = _fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var source = await db.FoodProducts.SingleAsync(p => p.Id == product.Id, TestContext.Current.CancellationToken);
            source.Name = "Исправленный продукт";
            source.CarbsPer100Grams = 99m;
            source.IsArchived = true;
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        var read = await GetJsonAsync(client, $"/api/meals/{id}");
        AssertSameMeal(created, read);
        await using var check = _fixture.Factory.Services.CreateAsyncScope();
        var checkDb = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var saved = await checkDb.Meals.AsNoTracking().Include(m => m.Items).SingleAsync(m => m.Id == id, TestContext.Current.CancellationToken);

        Assert.Equal(36m, saved.CarbsGrams);
        Assert.Equal(saved.CarbsGrams, saved.Items.Sum(i => i.CarbsGrams));
        Assert.Equal(20m, Assert.Single(saved.Items, i => i.Kind == MealItemKind.Product).CarbsPer100GramsSnapshot);
    }

    [Fact]
    public async Task ForeignAndMissingMeals_AreHiddenAndCannotBeDeleted()
    {
        var owner = await RegisterAsync();
        using var ownerClient = owner.Client;
        var other = await RegisterAsync();
        using var otherClient = other.Client;
        var created = await CreateAsync(ownerClient, Body(Manual()));
        var id = created.GetProperty("id").GetGuid();

        foreach (var inaccessibleId in new[] { id, Guid.NewGuid() })
        {
            using var read = await otherClient.GetAsync($"/api/meals/{inaccessibleId}", TestContext.Current.CancellationToken);
            await ExpectStatusAsync(read, HttpStatusCode.NotFound);
            using var delete = await otherClient.DeleteAsync($"/api/meals/{inaccessibleId}", TestContext.Current.CancellationToken);
            await ExpectStatusAsync(delete, HttpStatusCode.NotFound);
        }
        var list = await GetJsonAsync(otherClient, "/api/meals");

        Assert.Equal(0, list.GetProperty("totalCount").GetInt32());
        Assert.Empty(list.GetProperty("items").EnumerateArray());

        var unchanged = await GetJsonAsync(ownerClient, $"/api/meals/{id}");
        AssertSameMeal(created, unchanged);
    }

    [Theory]
    [InlineData("foreign")]
    [InlineData("archived")]
    [InlineData("missing")]
    public async Task UnavailableProduct_RejectsEntireMeal(string reason)
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        Guid productId;
        if (reason == "missing")
        {
            productId = Guid.NewGuid();
        }
        else
        {
            var ownerId = account.UserId;
            if (reason == "foreign")
            {
                var other = await RegisterAsync();
                using var otherClient = other.Client;
                ownerId = other.UserId;
            }
            productId = (await SeedProductAsync(ownerId, reason == "archived")).Id;
        }
        using var response = await client.PostAsJsonAsync("/api/meals", Body(Manual(), Product(productId)), TestContext.Current.CancellationToken);
        await ExpectProblemAsync(response, "items[1].foodProductId");
        await AssertNoMealsAsync(account.UserId);
    }

    [Fact]
    public async Task DateFiltersAndPagination_IncludeBoundariesAndUseStableOrder()
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var ids = new List<Guid>();

        foreach (var date in new[] { "2026-11-03T12:29Z", "2026-11-03T12:30Z", "2026-11-03T12:30Z", "2026-11-03T12:31Z" })
        {
            var meal = await CreateAsync(client, BodyAt(date, Manual()));
            ids.Add(meal.GetProperty("id").GetGuid());

        }
        var boundaryIds = ids.Skip(1).Take(2).OrderBy(id => id).ToArray();
        const string path = "/api/meals?from=2026-11-03T15:30:59%2B03:00&to=2026-11-03T12:30:01Z";
        var actual = new List<Guid>();

        for (var skip = 0; skip < 2; skip++)
        {
            var page = await GetJsonAsync(client, path + $"&skip={skip}&take=1");
            Assert.Equal(2, page.GetProperty("totalCount").GetInt32());
            Assert.Equal(skip, page.GetProperty("skip").GetInt32());
            Assert.Equal(1, page.GetProperty("take").GetInt32());
            actual.Add(Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        }

        Assert.Equal(boundaryIds, actual.ToArray());

        var empty = await GetJsonAsync(client, path + "&skip=2&take=1");

        Assert.Equal(2, empty.GetProperty("totalCount").GetInt32());
        Assert.Empty(empty.GetProperty("items").EnumerateArray());

        var all = await GetJsonAsync(client, "/api/meals");
        var expected = new[] { ids[3] }.Concat(boundaryIds).Append(ids[0]);

        Assert.Equal(4, all.GetProperty("totalCount").GetInt32());
        Assert.Equal(expected, all.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()));
        foreach (var query in new[] { "from=2026-11-03T12:30Z", "to=2026-11-03T12:30Z" })
        {
            var page = await GetJsonAsync(client, "/api/meals?" + query);
            Assert.Equal(3, page.GetProperty("totalCount").GetInt32());
        }
    }

    [Theory]
    [InlineData("skip=-1", "skip")]
    [InlineData("take=0", "take")]
    [InlineData("take=101", "take")]
    [InlineData("take=abc", "take")]
    [InlineData("from=", "from")]
    [InlineData("to=", "to")]
    [InlineData("from=wrong", "from")]
    [InlineData("to=2026-11-03", "to")]
    [InlineData("from=2026-11-03T12:30", "from")]
    [InlineData("from=2026-11-04T00:00Z&to=2026-11-03T00:00Z", "from")]
    public async Task InvalidQuery_ReturnsValidationProblem(string query, string field)
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        using var response = await client.GetAsync("/api/meals?" + query, TestContext.Current.CancellationToken);
        await ExpectProblemAsync(response, field);
    }

    // Данные Theory должны совпадать при обнаружении и выполнении в IDE.
    private static readonly Guid InvalidBodySourceId = Guid.Parse("11111111-1111-4111-8111-111111111111");

    public static TheoryData<string, string?> InvalidBodies => new()
    {
        { "{}", null },
        { """{"mealType":"Lunch","items":[{"kind":"ManualCarbs","name":"Test","carbsGrams":24}]}""", null },
        { """{"dateTime":"2026-11-03T12:30Z","items":[{"kind":"ManualCarbs","name":"Test","carbsGrams":24}]}""", null },
        { """{"dateTime":"2026-11-03T12:30Z","mealType":"Lunch"}""", null },
        { JsonSerializer.Serialize(new { dateTime = "2026-11-03T12:30Z", mealType = "Lunch", items = new[] { Manual() }, userId = InvalidBodySourceId }), null },
        { JsonSerializer.Serialize(BodyAt("2026-11-03T12:30", Manual())), null },
        { JsonSerializer.Serialize(BodyAt("2026-11-03", Manual())), null },
        { JsonSerializer.Serialize(Body()), "items" },
        { JsonSerializer.Serialize(Body(new object[] { null! })), "items[0]" },
        { JsonSerializer.Serialize(Body(Manual(24m, "   "))), "items[0].name" },
        { JsonSerializer.Serialize(Body(Manual(-1m))), "items[0].carbsGrams" },
        { JsonSerializer.Serialize(Body(Manual(600m), Manual(500m))), "items" },
        { JsonSerializer.Serialize(Body(new { kind = "RecipePortion", recipeId = InvalidBodySourceId, weightGrams = 100m })), null },
        { JsonSerializer.Serialize(Body(new { name = "Test", carbsGrams = 24m })), null },
        { JsonSerializer.Serialize(Body(new { kind = "ManualCarbs", name = "Test" })), null },
        { JsonSerializer.Serialize(Body(new { kind = "ManualCarbs", name = "Test", carbsGrams = 24m, foodProductId = InvalidBodySourceId })), null },
        { JsonSerializer.Serialize(Body(new { kind = "ManualCarbs", name = "Test", carbsGrams = 24m, snapshotCreatedAt = "2026-11-03T12:30Z" })), null },
        { JsonSerializer.Serialize(Body(new { kind = "Product", weightGrams = 100m })), null }
    };

    [Theory]
    [MemberData(nameof(InvalidBodies))]
    public async Task InvalidBody_Returns400WithoutSavingMealOrItems(string json, string? field)
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync("/api/meals", content, TestContext.Current.CancellationToken);
        await ExpectProblemAsync(response, field);
        await AssertNoMealsAsync(account.UserId);
    }

    [Fact]
    public async Task Delete_PreservesGlucoseAndInsulinWithNullMealId()
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var ct = TestContext.Current.CancellationToken;
        var meal = await CreateAsync(client, Body(Manual()));
        var mealId = meal.GetProperty("id").GetGuid();
        var measurement = new GlucoseMeasurement
        {
            Id = Guid.NewGuid(),
            UserId = account.UserId,
            MealId = mealId,
            DateTime = DateTime.UtcNow,
            Value = 5.5m
        };
        var dose = new InsulinDose
        {
            Id = Guid.NewGuid(),
            UserId = account.UserId,
            MealId = mealId,
            DateTime = DateTime.UtcNow,
            Units = 2m,
            DoseKind = DoseKind.Bolus,
            InsulinType = new InsulinType { Name = "Вымышленный тестовый инсулин", Kind = InsulinKind.Bolus }
        };
        await using (var scope = _fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.GlucoseMeasurements.Add(measurement);
            db.InsulinDoses.Add(dose);
            await db.SaveChangesAsync(ct);
        }
        using var response = await client.DeleteAsync($"/api/meals/{mealId}", ct);
        await ExpectStatusAsync(response, HttpStatusCode.NoContent);
        // Новый DbContext исключает влияние отслеживаемых сущностей на проверку FK.
        await using var check = _fixture.Factory.Services.CreateAsyncScope();
        var checkDb = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var savedMeasurement = await checkDb.GlucoseMeasurements.AsNoTracking().SingleAsync(g => g.Id == measurement.Id, ct);
        var savedDose = await checkDb.InsulinDoses.AsNoTracking().SingleAsync(d => d.Id == dose.Id, ct);

        Assert.Null(savedMeasurement.MealId);
        Assert.Null(savedDose.MealId);
        Assert.Equal(account.UserId, savedMeasurement.UserId);
        Assert.Equal(account.UserId, savedDose.UserId);
        Assert.Equal(5.5m, savedMeasurement.Value);
        Assert.Equal(2m, savedDose.Units);
        Assert.False(await checkDb.MealItems.AnyAsync(i => i.MealId == mealId, ct));
    }

    [Fact]
    public async Task Update_ChangesAddsAndRemovesRows_AndCanBeRepeated()
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var created = await CreateAsync(client, Body(Manual()));
        var mealId = created.GetProperty("id").GetGuid();
        var originalId = Assert.Single(created.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();
        var body = new
        {
            dateTime = "2026-11-07T15:30:45+03:00",
            mealType = "Dinner",
            description = "  Обновлённый ужин  ",
            items = new[] { UpdateManual(originalId, 36m), Manual(12m) }
        };

        var updated = await PutMealAsync(client, mealId, body);

        Assert.Equal(mealId, updated.GetProperty("id").GetGuid());
        Assert.Equal("2026-11-07T12:30Z", updated.GetProperty("dateTime").GetString());
        Assert.Equal("Dinner", updated.GetProperty("mealType").GetString());
        Assert.Equal("Обновлённый ужин", updated.GetProperty("description").GetString());
        Assert.Equal(48m, updated.GetProperty("carbsGrams").GetDecimal());
        Assert.Equal(4m, updated.GetProperty("breadUnits").GetDecimal());
        var rows = updated.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(2, rows.Length);
        var original = Assert.Single(rows, row => row.GetProperty("id").GetGuid() == originalId);
        Assert.Equal(36m, original.GetProperty("carbsGrams").GetDecimal());
        Assert.Equal("Исправленная строка", original.GetProperty("nameSnapshot").GetString());
        var addedId = Assert.Single(rows, row => row.GetProperty("id").GetGuid() != originalId).GetProperty("id").GetGuid();
        Assert.NotEqual(Guid.Empty, addedId);
        AssertSameMeal(updated, await GetJsonAsync(client, $"/api/meals/{mealId}"));

        // Во втором PUT оставляем одну строку. Повторяем запрос с её ID.
        var remainingBody = Body(UpdateManual(addedId, 12m));
        var remaining = await PutMealAsync(client, mealId, remainingBody);
        var repeated = await PutMealAsync(client, mealId, remainingBody);
        AssertSameMeal(remaining, repeated);
        AssertSameMeal(repeated, await GetJsonAsync(client, $"/api/meals/{mealId}"));
        Assert.Equal(addedId, Assert.Single(repeated.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(12m, repeated.GetProperty("carbsGrams").GetDecimal());
        Assert.Equal(1m, repeated.GetProperty("breadUnits").GetDecimal());

        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var saved = await db.Meals.AsNoTracking().Include(m => m.Items).SingleAsync(m => m.Id == mealId, ct);
        Assert.Equal(account.UserId, saved.UserId);
        Assert.Equal(addedId, Assert.Single(saved.Items).Id);
        Assert.Equal(saved.CarbsGrams, saved.Items.Sum(item => item.CarbsGrams));
        Assert.False(await db.MealItems.AnyAsync(item => item.Id == originalId, ct));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Update_UsesSavedSnapshot_WhenProductWasEditedAndArchived(bool changeWeight)
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var product = await SeedProductAsync(account.UserId);
        var created = await CreateAsync(client, Body(Product(product.Id)));
        var mealId = created.GetProperty("id").GetGuid();
        var original = Assert.Single(created.GetProperty("items").EnumerateArray());
        var itemId = original.GetProperty("id").GetGuid();

        await using (var scope = _fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var source = await db.FoodProducts.SingleAsync(p => p.Id == product.Id, TestContext.Current.CancellationToken);
            source.Name = "Исправленный источник";
            source.CarbsPer100Grams = 99m;
            source.IsArchived = true;
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var weight = changeWeight ? 200m : 150m;
        var updated = await PutMealAsync(client, mealId, new
        {
            dateTime = "2026-11-07T15:30+03:00",
            mealType = "Dinner",
            description = "Изменение записи после исправления каталога",
            items = new[] { new { kind = "Product", id = itemId, foodProductId = product.Id, weightGrams = weight } }
        });

        var row = Assert.Single(updated.GetProperty("items").EnumerateArray());
        Assert.Equal(itemId, row.GetProperty("id").GetGuid());
        Assert.Equal(weight, row.GetProperty("weightGrams").GetDecimal());
        Assert.Equal(changeWeight ? 40m : 30m, row.GetProperty("carbsGrams").GetDecimal());
        Assert.Equal(row.GetProperty("carbsGrams").GetDecimal(), updated.GetProperty("carbsGrams").GetDecimal());
        foreach (var field in new[] { "foodProductId", "nameSnapshot", "snapshotCreatedAt" })
            Assert.Equal(original.GetProperty(field).GetString(), row.GetProperty(field).GetString());
        Assert.Equal(20m, row.GetProperty("carbsPer100GramsSnapshot").GetDecimal());
        Assert.Equal(original.GetProperty("calculationVersion").GetInt32(), row.GetProperty("calculationVersion").GetInt32());
        AssertSameMeal(updated, await GetJsonAsync(client, $"/api/meals/{mealId}"));
    }

    [Fact]
    public async Task Update_ForeignAndMissingMeals_Return404()
    {
        var owner = await RegisterAsync();
        using var ownerClient = owner.Client;
        var other = await RegisterAsync();
        using var otherClient = other.Client;
        var created = await CreateAsync(ownerClient, Body(Manual()));
        var mealId = created.GetProperty("id").GetGuid();

        foreach (var id in new[] { mealId, Guid.NewGuid() })
        {
            using var response = await otherClient.PutAsJsonAsync(
                $"/api/meals/{id}", Body(Manual(36m)), TestContext.Current.CancellationToken);
            await ExpectStatusAsync(response, HttpStatusCode.NotFound);
        }

        await AssertMealUnchangedAsync(ownerClient, created);
        await AssertNoMealsAsync(other.UserId);
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("empty")]
    [InlineData("unknown")]
    [InlineData("another-meal")]
    [InlineData("foreign-item")]
    public async Task Update_InvalidRowId_DoesNotChangeEitherMeal(string scenario)
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var other = await RegisterAsync();
        using var otherClient = other.Client;
        var created = await CreateAsync(client, Body(Manual()));
        var secondClient = scenario == "foreign-item" ? otherClient : client;
        var second = await CreateAsync(secondClient, Body(Manual()));
        var mealId = created.GetProperty("id").GetGuid();
        var itemId = Assert.Single(created.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();
        var secondItemId = Assert.Single(second.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();
        var invalidId = scenario switch
        {
            "duplicate" => itemId,
            "empty" => Guid.Empty,
            "unknown" => Guid.NewGuid(),
            _ => secondItemId
        };

        using var response = await client.PutAsJsonAsync($"/api/meals/{mealId}",
            Body(UpdateManual(itemId, 36m), UpdateManual(invalidId, 12m)), TestContext.Current.CancellationToken);

        await ExpectProblemAsync(response, "items[1].id");
        await AssertMealUnchangedAsync(client, created);
        await AssertMealUnchangedAsync(secondClient, second);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Update_CannotChangeExistingRowKindOrProduct(bool changeProduct)
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var product = await SeedProductAsync(account.UserId);
        var replacement = await SeedProductAsync(account.UserId);
        var created = await CreateAsync(client, Body(Product(product.Id), Manual(6m)));
        var mealId = created.GetProperty("id").GetGuid();
        var rows = created.GetProperty("items").EnumerateArray().ToArray();
        var productId = Assert.Single(rows, i => i.GetProperty("kind").GetString() == "Product").GetProperty("id").GetGuid();
        var manualId = Assert.Single(rows, i => i.GetProperty("kind").GetString() == "ManualCarbs").GetProperty("id").GetGuid();
        object invalidRow = changeProduct
            ? new { kind = "Product", id = productId, foodProductId = replacement.Id, weightGrams = 200m }
            : UpdateManual(productId, 12m);

        using var response = await client.PutAsJsonAsync($"/api/meals/{mealId}",
            Body(UpdateManual(manualId, 12m), invalidRow), TestContext.Current.CancellationToken);

        await ExpectProblemAsync(response, changeProduct ? "items[1].foodProductId" : "items[1].kind");
        await AssertMealUnchangedAsync(client, created);
    }

    [Theory]
    [InlineData("foreign")]
    [InlineData("archived")]
    [InlineData("missing")]
    public async Task Update_UnavailableNewProduct_RejectsAllChanges(string reason)
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var other = await RegisterAsync();
        using var otherClient = other.Client;
        var product = await SeedProductAsync(reason == "foreign" ? other.UserId : account.UserId, reason == "archived");
        var sourceId = reason == "missing" ? Guid.NewGuid() : product.Id;
        var created = await CreateAsync(client, Body(Manual()));
        var mealId = created.GetProperty("id").GetGuid();
        var itemId = Assert.Single(created.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();

        using var response = await client.PutAsJsonAsync($"/api/meals/{mealId}",
            Body(UpdateManual(itemId, 36m), Manual(12m), Product(sourceId)), TestContext.Current.CancellationToken);

        await ExpectProblemAsync(response, "items[2].foodProductId");
        await AssertMealUnchangedAsync(client, created);
    }

    [Theory]
    [MemberData(nameof(InvalidBodies))]
    public async Task Update_InvalidBody_DoesNotChangeSavedMeal(string json, string? field)
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var created = await CreateAsync(client, Body(Manual()));
        var mealId = created.GetProperty("id").GetGuid();
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await client.PutAsync($"/api/meals/{mealId}", content, TestContext.Current.CancellationToken);
        await ExpectProblemAsync(response, field);
        await AssertMealUnchangedAsync(client, created);
    }

    [Fact]
    public async Task Update_TotalAboveLimit_PreservesCompositionAndMetadata()
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var created = await CreateAsync(client, Body(Manual(), Manual(12m, "Удаляемая строка")));
        var mealId = created.GetProperty("id").GetGuid();
        var itemId = created.GetProperty("items")[0].GetProperty("id").GetGuid();
        using var response = await client.PutAsJsonAsync($"/api/meals/{mealId}", new
        {
            dateTime = "2026-11-07T15:30+03:00",
            mealType = "Dinner",
            description = "Не должно сохраниться",
            items = new[] { UpdateManual(itemId, 600m), Manual(500m) }
        }, TestContext.Current.CancellationToken);

        await ExpectProblemAsync(response, "items");
        await AssertMealUnchangedAsync(client, created);
    }

    private async Task AssertMealUnchangedAsync(HttpClient client, JsonElement before)
    {
        var mealId = before.GetProperty("id").GetGuid();
        AssertSameMeal(before, await GetJsonAsync(client, $"/api/meals/{mealId}"));
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var savedIds = await db.MealItems.Where(i => i.MealId == mealId)
            .Select(i => i.Id).ToArrayAsync(TestContext.Current.CancellationToken);
        var expectedIds = before.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid());
        Assert.Equal(expectedIds.OrderBy(id => id), savedIds.OrderBy(id => id));
    }

    private static object UpdateManual(Guid id, decimal carbs) =>
        new { kind = "ManualCarbs", id, name = "Исправленная строка", carbsGrams = carbs };

    private static async Task<JsonElement> PutMealAsync(HttpClient client, Guid id, object body)
    {
        using var response = await client.PutAsJsonAsync($"/api/meals/{id}", body, TestContext.Current.CancellationToken);
        await ExpectStatusAsync(response, HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    private static void AssertSameMeal(JsonElement expected, JsonElement actual)
    {
        foreach (var field in new[] { "id", "dateTime", "mealType", "description" })
            Assert.Equal(expected.GetProperty(field).GetString(), actual.GetProperty(field).GetString());
        foreach (var field in new[] { "carbsGrams", "carbsGramsPerBreadUnit", "breadUnits" })
            Assert.Equal(expected.GetProperty(field).GetDecimal(), actual.GetProperty(field).GetDecimal());

        // Порядок строк состава не является частью текущего контракта.
        var expectedItems = expected.GetProperty("items").EnumerateArray().OrderBy(i => i.GetProperty("id").GetGuid()).ToArray();
        var actualItems = actual.GetProperty("items").EnumerateArray().OrderBy(i => i.GetProperty("id").GetGuid()).ToArray();

        Assert.Equal(expectedItems.Length, actualItems.Length);
        for (var index = 0; index < expectedItems.Length; index++)
        {
            var left = expectedItems[index];
            var right = actualItems[index];

            foreach (var field in new[] { "id", "kind", "foodProductId", "nameSnapshot", "snapshotCreatedAt", "recipeId" })
                Assert.Equal(left.GetProperty(field).GetString(), right.GetProperty(field).GetString());

            foreach (var field in new[] { "weightGrams", "carbsPer100GramsSnapshot", "carbsGrams", "finishedWeightGramsSnapshot" })
            {
                decimal? leftValue = left.GetProperty(field).ValueKind == JsonValueKind.Null ? null : left.GetProperty(field).GetDecimal();
                decimal? rightValue = right.GetProperty(field).ValueKind == JsonValueKind.Null ? null : right.GetProperty(field).GetDecimal();
                Assert.Equal(leftValue, rightValue);
            }
            Assert.Equal(left.GetProperty("calculationVersion").GetInt32(), right.GetProperty("calculationVersion").GetInt32());
            Assert.Equal(left.GetProperty("recipeIngredients").GetRawText(), right.GetProperty("recipeIngredients").GetRawText());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RecipePortion_Create_PersistsIndependentSnapshots(bool overrideFinishedWeight)
    {
        var ct = TestContext.Current.CancellationToken;
        var account = await RegisterAsync();
        using var client = account.Client;
        var recipe = await SeedRecipeAsync(account.UserId);
        object portion = overrideFinishedWeight
            ? new { kind = "RecipePortion", recipeId = recipe.Id, weightGrams = 150m, finishedWeightGrams = 300m }
            : new { kind = "RecipePortion", recipeId = recipe.Id, weightGrams = 150m };
        var before = DateTime.UtcNow;
        before = before.AddTicks(-(before.Ticks % TimeSpan.TicksPerMinute));
        var created = await CreateAsync(client, Body(Manual(6m), portion));
        var after = DateTime.UtcNow;
        var mealId = created.GetProperty("id").GetGuid();
        var expectedCarbs = overrideFinishedWeight ? 30m : 15m;
        Assert.Equal(expectedCarbs + 6m, created.GetProperty("carbsGrams").GetDecimal());
        Assert.Equal(overrideFinishedWeight ? 3m : 1.75m, created.GetProperty("breadUnits").GetDecimal());
        var responseItem = Assert.Single(created.GetProperty("items").EnumerateArray(), i => i.GetProperty("kind").GetString() == "RecipePortion");
        Assert.Equal("Тестовый рецепт", responseItem.GetProperty("nameSnapshot").GetString());
        Assert.Equal(expectedCarbs, responseItem.GetProperty("carbsGrams").GetDecimal());
        Assert.Equal(recipe.Id, responseItem.GetProperty("recipeId").GetGuid());
        Assert.Equal(overrideFinishedWeight ? 300m : 600m, responseItem.GetProperty("finishedWeightGramsSnapshot").GetDecimal());
        var responseIngredients = responseItem.GetProperty("recipeIngredients").EnumerateArray().ToArray();
        Assert.Equal(2, responseIngredients.Length);
        var responseIds = responseIngredients.Select(i => i.GetProperty("id").GetGuid()).ToArray();
        Assert.Equal(responseIds.OrderBy(id => id), responseIds);
        foreach (var source in recipe.Ingredients)
        {
            var snapshot = Assert.Single(responseIngredients, i => i.GetProperty("foodProductId").GetGuid() == source.FoodProductId);
            Assert.NotEqual(Guid.Empty, snapshot.GetProperty("id").GetGuid());
            Assert.Equal(source.ProductNameSnapshot, snapshot.GetProperty("productNameSnapshot").GetString());
            Assert.Equal(source.WeightGrams, snapshot.GetProperty("weightGramsSnapshot").GetDecimal());
            Assert.Equal(source.CarbsPer100GramsSnapshot, snapshot.GetProperty("carbsPer100GramsSnapshot").GetDecimal());
        }
        var manualResponse = Assert.Single(created.GetProperty("items").EnumerateArray(), i => i.GetProperty("kind").GetString() == "ManualCarbs");
        Assert.Equal(JsonValueKind.Null, manualResponse.GetProperty("recipeId").ValueKind);
        Assert.Equal(JsonValueKind.Null, manualResponse.GetProperty("finishedWeightGramsSnapshot").ValueKind);
        Assert.Empty(manualResponse.GetProperty("recipeIngredients").EnumerateArray());

        // Меняем и архивируем источники после создания порции.
        await using (var scope = _fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var source = await db.Recipes.Include(r => r.Ingredients).SingleAsync(r => r.Id == recipe.Id, ct);
            source.Name = "Изменённый рецепт";
            source.FinishedWeightGrams = 900m;
            source.IsArchived = true;
            foreach (var ingredient in source.Ingredients)
            {
                ingredient.WeightGrams = 1m;
                ingredient.ProductNameSnapshot = "Изменённый снимок";
                ingredient.CarbsPer100GramsSnapshot = 1m;
            }
            await db.SaveChangesAsync(ct);
        }

        await using var check = _fixture.Factory.Services.CreateAsyncScope();
        var checkDb = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var saved = await checkDb.Meals.AsNoTracking().Include(m => m.Items).ThenInclude(i => i.RecipeIngredients)
            .SingleAsync(m => m.Id == mealId, ct);
        Assert.Equal(account.UserId, saved.UserId);
        Assert.Equal(expectedCarbs + 6m, saved.CarbsGrams);
        var item = Assert.Single(saved.Items, i => i.Kind == MealItemKind.RecipePortion);
        Assert.Equal(responseItem.GetProperty("id").GetGuid(), item.Id);
        Assert.Equal(recipe.Id, item.RecipeId);
        Assert.Null(item.FoodProductId);
        Assert.Null(item.CarbsPer100GramsSnapshot);
        Assert.Equal("Тестовый рецепт", item.NameSnapshot);
        Assert.Equal(150m, item.WeightGrams);
        Assert.Equal(overrideFinishedWeight ? 300m : 600m, item.FinishedWeightGramsSnapshot);
        Assert.Equal(expectedCarbs, item.CarbsGrams);
        Assert.Equal(1, item.CalculationVersion);
        Assert.NotNull(item.SnapshotCreatedAt);
        Assert.InRange(item.SnapshotCreatedAt.Value, before, after);
        Assert.Equal(DateTimeKind.Utc, item.SnapshotCreatedAt.Value.Kind);
        Assert.Equal(0, item.SnapshotCreatedAt.Value.Ticks % TimeSpan.TicksPerMinute);
        Assert.Equal(2, item.RecipeIngredients.Count);
        foreach (var source in recipe.Ingredients)
        {
            var snapshot = Assert.Single(item.RecipeIngredients, i => i.FoodProductId == source.FoodProductId);
            Assert.NotEqual(Guid.Empty, snapshot.Id);
            Assert.NotEqual(source.Id, snapshot.Id);
            Assert.Equal(item.Id, snapshot.MealItemId);
            Assert.Equal(snapshot.Id, Assert.Single(responseIngredients,
                i => i.GetProperty("foodProductId").GetGuid() == source.FoodProductId).GetProperty("id").GetGuid());
            Assert.Equal(source.ProductNameSnapshot, snapshot.ProductNameSnapshot);
            Assert.Equal(source.WeightGrams, snapshot.WeightGramsSnapshot);
            Assert.Equal(source.CarbsPer100GramsSnapshot, snapshot.CarbsPer100GramsSnapshot);
        }
        var read = await GetJsonAsync(client, $"/api/meals/{mealId}");
        AssertSameMeal(created, read);
        var page = await GetJsonAsync(client, "/api/meals?skip=0&take=1");
        Assert.Equal(1, page.GetProperty("totalCount").GetInt32());
        AssertSameMeal(created, Assert.Single(page.GetProperty("items").EnumerateArray()));
    }

    [Theory]
    [InlineData("foreign")]
    [InlineData("archived")]
    [InlineData("missing")]
    public async Task RecipePortion_Create_UnavailableRecipeRejectsEntireMeal(string reason)
    {
        var ct = TestContext.Current.CancellationToken;
        var account = await RegisterAsync();
        using var client = account.Client;
        var other = await RegisterAsync();
        using var otherClient = other.Client;
        var recipe = await SeedRecipeAsync(reason == "foreign" ? other.UserId : account.UserId, reason == "archived");
        var recipeId = reason == "missing" ? Guid.NewGuid() : recipe.Id;
        using var response = await client.PostAsJsonAsync("/api/meals",
            Body(Manual(), new { kind = "RecipePortion", recipeId, weightGrams = 150m }), ct);
        await ExpectProblemAsync(response, "items[1].recipeId");
        await AssertNoMealsAsync(account.UserId);
    }

    [Fact]
    public async Task RecipePortion_Create_PortionAboveRecipeOutputRejectsEntireMeal()
    {
        var account = await RegisterAsync();
        using var client = account.Client;
        var recipe = await SeedRecipeAsync(account.UserId);
        using var response = await client.PostAsJsonAsync("/api/meals",
            Body(Manual(), new { kind = "RecipePortion", recipeId = recipe.Id, weightGrams = 601m }), TestContext.Current.CancellationToken);
        await ExpectProblemAsync(response, "items[1].weightGrams");
        await AssertNoMealsAsync(account.UserId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RecipePortion_Update_UsesSavedSnapshotsAfterRecipeEdit(bool changeWeight)
    {
        var ct = TestContext.Current.CancellationToken;
        var account = await RegisterAsync();
        using var client = account.Client;
        var recipe = await SeedRecipeAsync(account.UserId);
        var created = await CreateAsync(client, Body(new { kind = "RecipePortion", recipeId = recipe.Id, weightGrams = 150m }));
        var mealId = created.GetProperty("id").GetGuid();
        var originalRow = Assert.Single(created.GetProperty("items").EnumerateArray());
        var itemId = originalRow.GetProperty("id").GetGuid();
        await using (var scope = _fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var source = await db.Recipes.Include(r => r.Ingredients).SingleAsync(r => r.Id == recipe.Id, ct);
            source.Name = "Изменённый рецепт";
            source.IsArchived = true;
            source.FinishedWeightGrams = 900m;
            foreach (var ingredient in source.Ingredients)
            {
                ingredient.WeightGrams = 1m;
                ingredient.CarbsPer100GramsSnapshot = 1m;
                ingredient.ProductNameSnapshot = "Изменённый ингредиент";
            }
            await db.SaveChangesAsync(ct);
        }
        var weight = changeWeight ? 300m : 150m;
        using var response = await client.PutAsJsonAsync($"/api/meals/{mealId}",
            Body(new { kind = "RecipePortion", id = itemId, recipeId = recipe.Id, weightGrams = weight }), ct);
        await ExpectStatusAsync(response, HttpStatusCode.OK);
        var updated = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(changeWeight ? 30m : 15m, updated.GetProperty("carbsGrams").GetDecimal());
        Assert.Equal(changeWeight ? 2.5m : 1.25m, updated.GetProperty("breadUnits").GetDecimal());
        var row = Assert.Single(updated.GetProperty("items").EnumerateArray());
        Assert.Equal(itemId, row.GetProperty("id").GetGuid());
        Assert.Equal("Тестовый рецепт", row.GetProperty("nameSnapshot").GetString());
        Assert.Equal(originalRow.GetProperty("snapshotCreatedAt").GetString(), row.GetProperty("snapshotCreatedAt").GetString());
        Assert.Equal(recipe.Id, row.GetProperty("recipeId").GetGuid());
        Assert.Equal(600m, row.GetProperty("finishedWeightGramsSnapshot").GetDecimal());
        Assert.Equal(originalRow.GetProperty("recipeIngredients").GetRawText(), row.GetProperty("recipeIngredients").GetRawText());
        AssertSameMeal(updated, await GetJsonAsync(client, $"/api/meals/{mealId}"));
        await using var check = _fixture.Factory.Services.CreateAsyncScope();
        var checkDb = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var saved = await checkDb.MealItems.AsNoTracking().Include(i => i.RecipeIngredients).SingleAsync(i => i.Id == itemId, ct);
        Assert.Equal(weight, saved.WeightGrams);
        Assert.Equal(changeWeight ? 30m : 15m, saved.CarbsGrams);
        Assert.Equal(600m, saved.FinishedWeightGramsSnapshot);
        Assert.Equal(recipe.Id, saved.RecipeId);
        Assert.Equal(1, saved.CalculationVersion);
        Assert.Equal(2, saved.RecipeIngredients.Count);
        foreach (var ingredient in recipe.Ingredients)
        {
            var snapshot = Assert.Single(saved.RecipeIngredients, i => i.FoodProductId == ingredient.FoodProductId);
            Assert.Equal(ingredient.WeightGrams, snapshot.WeightGramsSnapshot);
            Assert.Equal(ingredient.CarbsPer100GramsSnapshot, snapshot.CarbsPer100GramsSnapshot);
            Assert.Equal(ingredient.ProductNameSnapshot, snapshot.ProductNameSnapshot);
        }
    }

    [Theory]
    [InlineData("recipeId", "null", "items[1].recipeId")]
    [InlineData("finishedWeightGrams", "null", "items[1].finishedWeightGrams")]
    [InlineData("finishedWeightGrams", "0", "items[1].finishedWeightGrams")]
    [InlineData("finishedWeightGrams", "-1", "items[1].finishedWeightGrams")]
    [InlineData("finishedWeightGrams", "100000.01", "items[1].finishedWeightGrams")]
    [InlineData("finishedWeightGrams", "300.001", "items[1].finishedWeightGrams")]
    [InlineData("finishedWeightGrams", "100", "items[1].weightGrams")]
    [InlineData("weightGrams", "601", "items[1].weightGrams")]
    public async Task RecipePortion_Update_InvalidChangeDoesNotSaveOtherRows(string property, string json, string field)
    {
        var ct = TestContext.Current.CancellationToken;
        var account = await RegisterAsync();
        using var client = account.Client;
        var recipe = await SeedRecipeAsync(account.UserId);
        var created = await CreateAsync(client, Body(Manual(6m), new { kind = "RecipePortion", recipeId = recipe.Id, weightGrams = 150m }));
        var mealId = created.GetProperty("id").GetGuid();
        var rows = created.GetProperty("items").EnumerateArray().ToArray();
        var itemId = Assert.Single(rows, i => i.GetProperty("kind").GetString() == "RecipePortion").GetProperty("id").GetGuid();
        var manualId = Assert.Single(rows, i => i.GetProperty("kind").GetString() == "ManualCarbs").GetProperty("id").GetGuid();
        var portion = new Dictionary<string, object>
        {
            ["kind"] = "RecipePortion",
            ["id"] = itemId,
            ["recipeId"] = recipe.Id,
            ["weightGrams"] = 150m
        };
        portion[property] = property == "recipeId" ? Guid.NewGuid() : JsonSerializer.Deserialize<JsonElement>(json);
        using var response = await client.PutAsJsonAsync($"/api/meals/{mealId}",
            Body(new { kind = "ManualCarbs", id = manualId, name = "Изменённая строка", carbsGrams = 12m }, portion), ct);
        await ExpectProblemAsync(response, field);
        AssertSameMeal(created, await GetJsonAsync(client, $"/api/meals/{mealId}"));
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var saved = await db.Meals.AsNoTracking().Include(m => m.Items).SingleAsync(m => m.Id == mealId, ct);
        Assert.Equal(21m, saved.CarbsGrams);
        Assert.Equal(6m, Assert.Single(saved.Items, i => i.Id == manualId).CarbsGrams);
        Assert.Equal(150m, Assert.Single(saved.Items, i => i.Id == itemId).WeightGrams);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RecipePortion_Update_AddsNewPortionWithOptionalOutput(bool overrideFinishedWeight)
    {
        var ct = TestContext.Current.CancellationToken;
        var account = await RegisterAsync();
        using var client = account.Client;
        var recipe = await SeedRecipeAsync(account.UserId);
        var product = await SeedProductAsync(account.UserId);
        var created = await CreateAsync(client, Body(Product(product.Id)));
        var mealId = created.GetProperty("id").GetGuid();
        var productItemId = Assert.Single(created.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();
        var oldSnapshotTime = new DateTime(2020, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        await using (var setup = _fixture.Factory.Services.CreateAsyncScope())
        {
            var setupDb = setup.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var oldItem = await setupDb.MealItems.SingleAsync(i => i.Id == productItemId, ct);
            oldItem.SnapshotCreatedAt = oldSnapshotTime;
            await setupDb.SaveChangesAsync(ct);
        }
        object portion = overrideFinishedWeight
            ? new { kind = "RecipePortion", recipeId = recipe.Id, weightGrams = 150m, finishedWeightGrams = 300m }
            : new { kind = "RecipePortion", recipeId = recipe.Id, weightGrams = 150m };
        var before = DateTime.UtcNow;
        before = before.AddTicks(-(before.Ticks % TimeSpan.TicksPerMinute));
        using var response = await client.PutAsJsonAsync($"/api/meals/{mealId}",
            Body(new { kind = "Product", id = productItemId, foodProductId = product.Id, weightGrams = 150m }, portion), ct);
        var after = DateTime.UtcNow;
        await ExpectStatusAsync(response, HttpStatusCode.OK);
        var updated = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(overrideFinishedWeight ? 60m : 45m, updated.GetProperty("carbsGrams").GetDecimal());
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var saved = await db.MealItems.AsNoTracking().Include(i => i.RecipeIngredients)
            .SingleAsync(i => i.MealId == mealId && i.Kind == MealItemKind.RecipePortion, ct);
        Assert.NotEqual(Guid.Empty, saved.Id);
        Assert.Equal(overrideFinishedWeight ? 300m : 600m, saved.FinishedWeightGramsSnapshot);
        Assert.Equal(overrideFinishedWeight ? 30m : 15m, saved.CarbsGrams);
        Assert.Equal(2, saved.RecipeIngredients.Count);
        Assert.NotNull(saved.SnapshotCreatedAt);
        Assert.InRange(saved.SnapshotCreatedAt.Value, before, after);
        Assert.Equal(DateTimeKind.Utc, saved.SnapshotCreatedAt.Value.Kind);
        Assert.Equal(0, saved.SnapshotCreatedAt.Value.Ticks % TimeSpan.TicksPerMinute);
        var oldSaved = await db.MealItems.AsNoTracking().SingleAsync(i => i.Id == productItemId, ct);
        Assert.Equal(oldSnapshotTime, oldSaved.SnapshotCreatedAt);
        var responseItems = updated.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(saved.SnapshotCreatedAt.Value, Assert.Single(responseItems,
            i => i.GetProperty("id").GetGuid() == saved.Id).GetProperty("snapshotCreatedAt").GetDateTime());
        Assert.Equal(oldSnapshotTime, Assert.Single(responseItems,
            i => i.GetProperty("id").GetGuid() == productItemId).GetProperty("snapshotCreatedAt").GetDateTime());
    }

    [Theory]
    [InlineData("150", "300", "30", "3")]
    [InlineData("300", "300", "60", "5.5")]
    [InlineData("150", "600", "15", "1.75")]
    [InlineData("0.01", "0.01", "60", "5.5")]
    [InlineData("150", "100000", "0.09", "0.51")]
    public async Task RecipePortion_Update_CorrectsOutputUsingSavedComposition(
        string weightText, string outputText, string carbsText, string breadUnitsText)
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        var weight = decimal.Parse(weightText, culture);
        var output = decimal.Parse(outputText, culture);
        var expectedCarbs = decimal.Parse(carbsText, culture);
        var expectedBreadUnits = decimal.Parse(breadUnitsText, culture);
        var ct = TestContext.Current.CancellationToken;
        var account = await RegisterAsync();
        using var client = account.Client;
        var recipe = await SeedRecipeAsync(account.UserId);
        var created = await CreateAsync(client, Body(Manual(6m), new { kind = "RecipePortion", recipeId = recipe.Id, weightGrams = 150m }));
        var mealId = created.GetProperty("id").GetGuid();
        var rows = created.GetProperty("items").EnumerateArray().ToArray();
        var original = Assert.Single(rows, i => i.GetProperty("kind").GetString() == "RecipePortion");
        var itemId = original.GetProperty("id").GetGuid();
        var manualId = Assert.Single(rows, i => i.GetProperty("kind").GetString() == "ManualCarbs").GetProperty("id").GetGuid();
        await using (var scope = _fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var source = await db.Recipes.Include(r => r.Ingredients).SingleAsync(r => r.Id == recipe.Id, ct);
            source.IsArchived = true;
            source.FinishedWeightGrams = 900m;
            foreach (var ingredient in source.Ingredients)
                ingredient.CarbsPer100GramsSnapshot = 1m;
            await db.SaveChangesAsync(ct);
        }
        using var response = await client.PutAsJsonAsync($"/api/meals/{mealId}", Body(
            new { kind = "ManualCarbs", id = manualId, name = "Ручной ввод", carbsGrams = 6m },
            new { kind = "RecipePortion", id = itemId, recipeId = recipe.Id, weightGrams = weight, finishedWeightGrams = output }), ct);
        await ExpectStatusAsync(response, HttpStatusCode.OK);
        var updated = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(expectedCarbs + 6m, updated.GetProperty("carbsGrams").GetDecimal());
        Assert.Equal(expectedBreadUnits, updated.GetProperty("breadUnits").GetDecimal());
        var row = Assert.Single(updated.GetProperty("items").EnumerateArray(), i => i.GetProperty("id").GetGuid() == itemId);
        Assert.Equal(expectedCarbs, row.GetProperty("carbsGrams").GetDecimal());
        Assert.Equal(weight, row.GetProperty("weightGrams").GetDecimal());
        Assert.Equal(output, row.GetProperty("finishedWeightGramsSnapshot").GetDecimal());
        foreach (var field in new[] { "recipeId", "nameSnapshot", "snapshotCreatedAt", "recipeIngredients", "calculationVersion" })
            Assert.Equal(original.GetProperty(field).GetRawText(), row.GetProperty(field).GetRawText());
        AssertSameMeal(updated, await GetJsonAsync(client, $"/api/meals/{mealId}"));

        // Следующее редактирование без finishedWeightGrams сохраняет исправленный выход.
        using var repeated = await client.PutAsJsonAsync($"/api/meals/{mealId}", Body(
            new { kind = "ManualCarbs", id = manualId, name = "Ручной ввод", carbsGrams = 6m },
            new { kind = "RecipePortion", id = itemId, recipeId = recipe.Id, weightGrams = weight }), ct);
        await ExpectStatusAsync(repeated, HttpStatusCode.OK);
        AssertSameMeal(updated, await repeated.Content.ReadFromJsonAsync<JsonElement>(ct));
        AssertSameMeal(updated, await GetJsonAsync(client, $"/api/meals/{mealId}"));
    }

    private async Task<Recipe> SeedRecipeAsync(Guid userId, bool archived = false)
    {
        var first = await SeedProductAsync(userId);
        var second = await SeedProductAsync(null);
        var recipe = new Recipe
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Name = "Тестовый рецепт",
            FinishedWeightGrams = 600m,
            IsArchived = archived
        };
        recipe.Ingredients.Add(new RecipeIngredient
        {
            Id = Guid.NewGuid(),
            RecipeId = recipe.Id,
            FoodProductId = first.Id,
            ProductNameSnapshot = "Первый снимок",
            WeightGrams = 200m,
            CarbsPer100GramsSnapshot = 25m
        });
        recipe.Ingredients.Add(new RecipeIngredient
        {
            Id = Guid.NewGuid(),
            RecipeId = recipe.Id,
            FoodProductId = second.Id,
            ProductNameSnapshot = "Второй снимок",
            WeightGrams = 100m,
            CarbsPer100GramsSnapshot = 10m
        });
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Recipes.Add(recipe);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return recipe;
    }

    private static object Manual(decimal carbs = 24m, string name = "Ручной ввод") => new { kind = "ManualCarbs", name, carbsGrams = carbs };

    private static object Product(Guid id) => new { kind = "Product", foodProductId = id, weightGrams = 150m };
    private static object Body(params object[] items) => BodyAt("2026-11-03T15:30:45+03:00", items);
    private static object BodyAt(string dateTime, params object[] items) => new { dateTime, mealType = "Lunch", description = "Тестовый обед", items };

    private async Task<(HttpClient Client, Guid UserId)> RegisterAsync()
    {
        var client = _fixture.CreateClient();
        try
        {
            var suffix = Guid.NewGuid().ToString("N");
            using var response = await client.PostAsJsonAsync("/api/auth/register", new
            {
                userName = "meal" + suffix,
                email = $"meal{suffix}@example.com",
                password = "Test!" + Guid.NewGuid().ToString("N")
            }, TestContext.Current.CancellationToken);
            await ExpectStatusAsync(response, HttpStatusCode.OK);
            var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(TestContext.Current.CancellationToken);

            Assert.NotNull(auth);

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
            return (client, auth.UserId);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private async Task<FoodProduct> SeedProductAsync(Guid? ownerId, bool archived = false)
    {
        var product = new FoodProduct
        {
            Id = Guid.NewGuid(),
            OwnerId = ownerId,
            Name = "Вымышленный продукт",
            CarbsPer100Grams = 20m,
            IsArchived = archived
        };
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.FoodProducts.Add(product);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        return product;
    }

    private async Task AssertNoMealsAsync(Guid userId)
    {
        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var ct = TestContext.Current.CancellationToken;
        Assert.False(await db.Meals.AnyAsync(m => m.UserId == userId, ct));
        // Проверяем также отсутствие строк без родительского Meal.
        Assert.False(await db.MealItems.AnyAsync(i => !db.Meals.Any(m => m.Id == i.MealId), ct));
    }

    private static async Task<JsonElement> CreateAsync(HttpClient client, object body)
    {
        using var response = await client.PostAsJsonAsync("/api/meals", body, TestContext.Current.CancellationToken);
        await ExpectStatusAsync(response, HttpStatusCode.Created);
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    private static async Task<JsonElement> GetJsonAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
        await ExpectStatusAsync(response, HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    private static async Task ExpectStatusAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == expected, $"Ожидался HTTP {(int)expected}, получен {(int)response.StatusCode}.\n{body}");
    }

    private static async Task ExpectProblemAsync(HttpResponseMessage response, string? field)
    {
        await ExpectStatusAsync(response, HttpStatusCode.BadRequest);

        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.Equal(400, problem.Status);
        Assert.NotEmpty(problem.Errors);

        if (field is not null)
        {
            Assert.Contains(problem.Errors.Keys, key => key.Equals(field, StringComparison.OrdinalIgnoreCase)
                || key.EndsWith("." + field, StringComparison.OrdinalIgnoreCase));
        }
    }
}
