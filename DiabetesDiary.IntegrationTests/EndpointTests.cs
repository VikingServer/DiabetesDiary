using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Enums;
using DiabetesDiary.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class EndpointTests : IClassFixture<ApiFixture>
{
    private readonly ApiFixture _fixture;

    private const string TestPassword = "TestPassword123!";

    public EndpointTests(ApiFixture fixture)
    {
        _fixture = fixture;
    }

    // Проверяем и статус, и читаемое сообщение при ошибке.
    private static async Task ExpectStatusAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(response.StatusCode == expected, $"Ожидался HTTP {(int)expected}, " + $"получен HTTP {(int)response.StatusCode}.\n{body}");
    }

    private static async Task<JsonObject> ReadObjectAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonObject>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(body);

        return body;
    }

    // Каждый тест получает собственного пользователя.
    private async Task<HttpClient> RegisterUserAsync(string? email = null)
    {
        var client = _fixture.CreateClient();
        var suffix = Guid.NewGuid().ToString("N");

        var response = await client.PostAsJsonAsync(
            "/api/Auth/register",
            new
            {
                userName = $"user{suffix}",
                email = email ?? $"user{suffix}@example.com",
                password = TestPassword
            }, cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(response, HttpStatusCode.OK);

        var body = await ReadObjectAsync(response);
        var token = body["token"]!.GetValue<string>();

        Assert.False(string.IsNullOrWhiteSpace(token));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private static object Measurement(decimal value = 5.6m, string dateTime = "2026-10-22T05:00:00Z", object? measurementType = null, Guid? mealId = null)
    {
        return new
        {
            value,
            measurementType = measurementType ?? "Fasting",
            dateTime,
            mealId
        };
    }

    private static async Task<Guid> CreateMeasurementAsync(HttpClient client, object request)
    {
        var response = await client.PostAsJsonAsync("/api/glucose-measurements", request, cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(response, HttpStatusCode.Created);

        var body = await ReadObjectAsync(response);

        return body["id"]!.GetValue<Guid>();
    }

    [Fact]
    public async Task Register_And_Login_ReturnToken()
    {
        var email = $"login{Guid.NewGuid():N}@example.com";

        using var client = await RegisterUserAsync(email);

        // Вход проверяем без ранее полученного токена.
        client.DefaultRequestHeaders.Authorization = null;

        var response = await client.PostAsJsonAsync(
            "/api/Auth/login",
            new
            {
                email,
                password = TestPassword
            }, cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(response, HttpStatusCode.OK);

        var body = await ReadObjectAsync(response);

        Assert.Equal(email, body["email"]!.GetValue<string>());
        Assert.False(string.IsNullOrWhiteSpace(body["token"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Login_WithWrongPassword_Returns401()
    {
        var email = $"wrong{Guid.NewGuid():N}@example.com";

        using var client = await RegisterUserAsync(email);
        client.DefaultRequestHeaders.Authorization = null;

        var response = await client.PostAsJsonAsync(
            "/api/Auth/login",
            new
            {
                email,
                password = "WrongPassword123!"
            }, cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Register_WithDifferentEmails_ReturnsDistinctUsers()
    {
        var firstEmail = $"first{Guid.NewGuid():N}@example.com";
        var secondEmail = $"second{Guid.NewGuid():N}@example.com";

        using var first = await RegisterUserAsync(firstEmail);
        using var second = _fixture.CreateClient();

        var response = await second.PostAsJsonAsync(
            "/api/Auth/register",
            new
            {
                userName = $"another{Guid.NewGuid():N}",
                email = secondEmail,
                password = TestPassword
            }, cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(response, HttpStatusCode.OK);

        var registered = await ReadObjectAsync(response);
        Assert.Equal(secondEmail, registered["email"]!.GetValue<string>());
        Assert.NotEqual(Guid.Empty, registered["userId"]!.GetValue<Guid>());

        var token = registered["token"]!.GetValue<string>();
        Assert.False(string.IsNullOrWhiteSpace(token));
        second.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var firstProfileResponse = await first.GetAsync("/api/users/me", cancellationToken: TestContext.Current.CancellationToken);
        var secondProfileResponse = await second.GetAsync("/api/users/me", cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(firstProfileResponse, HttpStatusCode.OK);
        await ExpectStatusAsync(secondProfileResponse, HttpStatusCode.OK);

        var firstProfile = await ReadObjectAsync(firstProfileResponse);
        var secondProfile = await ReadObjectAsync(secondProfileResponse);

        Assert.Equal(firstEmail, firstProfile["email"]!.GetValue<string>());
        Assert.Equal(secondEmail, secondProfile["email"]!.GetValue<string>());
        Assert.Equal(registered["userId"]!.GetValue<Guid>(), secondProfile["id"]!.GetValue<Guid>());
        Assert.NotEqual(firstProfile["id"]!.GetValue<Guid>(), secondProfile["id"]!.GetValue<Guid>());
    }

    [Theory]
    [InlineData("GET", "/api/users/me")]
    [InlineData("PUT", "/api/users/me/target-range")]
    [InlineData("GET", "/api/glucose-measurements")]
    [InlineData("POST", "/api/glucose-measurements")]
    public async Task ProtectedEndpoint_WithoutToken_Returns401(string method, string path)
    {
        using var client = _fixture.CreateClient();

        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        request.Content = JsonContent.Create(new { });

        var response = await client.SendAsync(request, cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Profile_ReturnsCurrentUser()
    {
        var email = $"profile{Guid.NewGuid():N}@example.com";

        using var client = await RegisterUserAsync(email);

        var response = await client.GetAsync("/api/users/me", cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(response, HttpStatusCode.OK);

        var body = await ReadObjectAsync(response);

        Assert.Equal(email, body["email"]!.GetValue<string>());
        Assert.NotEqual(Guid.Empty, body["id"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task TargetRange_Update_IsPersisted()
    {
        using var client = await RegisterUserAsync();

        var updateResponse = await client.PutAsJsonAsync(
            "/api/users/me/target-range",
            new
            {
                targetMin = 4.0m,
                targetMax = 9.0m
            }, cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(updateResponse, HttpStatusCode.OK);

        // Проверяем отдельным запросом, что значения сохранились.
        var getResponse = await client.GetAsync("/api/users/me", cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(getResponse, HttpStatusCode.OK);

        var body = await ReadObjectAsync(getResponse);

        Assert.Equal(4.0m, body["targetMin"]!.GetValue<decimal>());
        Assert.Equal(9.0m, body["targetMax"]!.GetValue<decimal>());
    }

    [Theory]
    [InlineData(4, 9)]
    [InlineData(5, 10)]
    public async Task TargetRange_WithValidOrder_IsPersisted(int min, int max)
    {
        using var client = await RegisterUserAsync();

        var response = await client.PutAsJsonAsync(
            "/api/users/me/target-range",
            new
            {
                targetMin = min,
                targetMax = max
            }, cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(response, HttpStatusCode.OK);

        var updated = await ReadObjectAsync(response);
        Assert.Equal((decimal)min, updated["targetMin"]!.GetValue<decimal>());
        Assert.Equal((decimal)max, updated["targetMax"]!.GetValue<decimal>());

        var profileResponse = await client.GetAsync("/api/users/me", cancellationToken: TestContext.Current.CancellationToken);
        await ExpectStatusAsync(profileResponse, HttpStatusCode.OK);

        var profile = await ReadObjectAsync(profileResponse);
        Assert.Equal((decimal)min, profile["targetMin"]!.GetValue<decimal>());
        Assert.Equal((decimal)max, profile["targetMax"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task Measurement_CreateReadUpdateDelete_Works()
    {
        using var client = await RegisterUserAsync();

        // Создание.
        var id = await CreateMeasurementAsync(client, Measurement());

        var path = $"/api/glucose-measurements/{id}";

        // Чтение.
        var getResponse = await client.GetAsync(path, cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(getResponse, HttpStatusCode.OK);

        var created = await ReadObjectAsync(getResponse);

        Assert.Equal(id, created["id"]!.GetValue<Guid>());
        Assert.Equal(5.6m, created["value"]!.GetValue<decimal>());
        Assert.Equal("Fasting", created["measurementType"]!.GetValue<string>());

        // Изменение.
        var updateResponse = await client.PutAsJsonAsync(path, Measurement(value: 6.1m, measurementType: "BeforeMeal"), cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(updateResponse, HttpStatusCode.OK);

        // Повторное чтение проверяет сохранение.
        var updatedResponse = await client.GetAsync(path, cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(updatedResponse, HttpStatusCode.OK);

        var updated = await ReadObjectAsync(updatedResponse);

        Assert.Equal(6.1m, updated["value"]!.GetValue<decimal>());
        Assert.Equal("BeforeMeal", updated["measurementType"]!.GetValue<string>());

        // Удаление.
        var deleteResponse = await client.DeleteAsync(path, cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(deleteResponse, HttpStatusCode.NoContent);

        var missingResponse = await client.GetAsync(path, cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(missingResponse, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Measurements_DateFilter_ReturnsMatchingRecords()
    {
        using var client = await RegisterUserAsync();

        var firstId = await CreateMeasurementAsync(client, Measurement(dateTime: "2026-10-22T05:00:00Z"));

        await CreateMeasurementAsync(client, Measurement(value: 7.2m, dateTime: "2026-10-22T07:00:00Z"));

        var response = await client.GetAsync("/api/glucose-measurements" + "?from=2026-10-22T04:00:00Z" + "&to=2026-10-22T06:00:00Z", cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(response, HttpStatusCode.OK);

        var items = await response.Content.ReadFromJsonAsync<JsonArray>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(items);
        Assert.Single(items);
        Assert.Equal(firstId, items[0]!["id"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task Measurements_OtherUser_CannotAccessRecords()
    {
        using var owner = await RegisterUserAsync();
        using var other = await RegisterUserAsync();

        var id = await CreateMeasurementAsync(owner, Measurement());

        var path = $"/api/glucose-measurements/{id}";

        var listResponse = await other.GetAsync("/api/glucose-measurements", cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(listResponse, HttpStatusCode.OK);

        var items = await listResponse.Content.ReadFromJsonAsync<JsonArray>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(items);
        Assert.Empty(items);

        var readResponse = await other.GetAsync(path, cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(readResponse, HttpStatusCode.NotFound);

        var updateResponse = await other.PutAsJsonAsync(path, Measurement(value: 8.0m), cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(updateResponse, HttpStatusCode.NotFound);

        var deleteResponse = await other.DeleteAsync(path, cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(deleteResponse, HttpStatusCode.NotFound);

        // Проверяем, что попытки другого пользователя
        // не изменили исходную запись.
        var ownerResponse = await owner.GetAsync(path, cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(ownerResponse, HttpStatusCode.OK);

        var body = await ReadObjectAsync(ownerResponse);

        Assert.Equal(5.6m, body["value"]!.GetValue<decimal>());
    }

    [Theory]
    [InlineData("Fasting")]
    [InlineData("BeforeMeal")]
    [InlineData("AfterMeal")]
    [InlineData("BeforeSleep")]
    [InlineData("Night")]
    [InlineData("Random")]
    public async Task Measurement_KnownStringType_IsPersisted(string measurementType)
    {
        using var client = await RegisterUserAsync();

        var response = await client.PostAsJsonAsync("/api/glucose-measurements", Measurement(measurementType: measurementType), cancellationToken: TestContext.Current.CancellationToken);

        await ExpectStatusAsync(response, HttpStatusCode.Created);

        var created = await ReadObjectAsync(response);
        var id = created["id"]!.GetValue<Guid>();
        Assert.NotEqual(Guid.Empty, id);
        Assert.Equal(measurementType, created["measurementType"]!.GetValue<string>());
        Assert.Equal(5.6m, created["value"]!.GetValue<decimal>());

        var getResponse = await client.GetAsync($"/api/glucose-measurements/{id}", cancellationToken: TestContext.Current.CancellationToken);
        await ExpectStatusAsync(getResponse, HttpStatusCode.OK);

        var saved = await ReadObjectAsync(getResponse);
        Assert.Equal(id, saved["id"]!.GetValue<Guid>());
        Assert.Equal(measurementType, saved["measurementType"]!.GetValue<string>());
        Assert.Equal(5.6m, saved["value"]!.GetValue<decimal>());
    }

    // Ожидаемое поведение: некорректные данные отклоняются с HTTP 400.
    // Эти тесты воспроизводят ошибки, найденные при ручной проверке API.
    [Fact]
    [Trait("Category", "Validation")]
    public async Task TargetRange_NegativeValues_Returns400_AndPreservesProfile()
    {
        using var client = await RegisterUserAsync();
        var cancellationToken = TestContext.Current.CancellationToken;

        using var beforeResponse = await client.GetAsync("/api/users/me", cancellationToken);
        await ExpectStatusAsync(beforeResponse, HttpStatusCode.OK);
        var before = await ReadObjectAsync(beforeResponse);

        using var response = await client.PutAsJsonAsync("/api/users/me/target-range", new { targetMin = -5.0m, targetMax = -1.0m }, cancellationToken);

        var problem = await ExpectValidationErrorAsync(response, "targetMin", "Границы целевого диапазона должны быть больше нуля.");
        var errors = problem["errors"]!;
        Assert.Equal("Границы целевого диапазона должны быть больше нуля.", errors["targetMax"]![0]!.GetValue<string>());

        using var afterResponse = await client.GetAsync("/api/users/me", cancellationToken);
        await ExpectStatusAsync(afterResponse, HttpStatusCode.OK);
        var after = await ReadObjectAsync(afterResponse);

        Assert.Equal(before["targetMin"]!.GetValue<decimal>(), after["targetMin"]!.GetValue<decimal>());
        Assert.Equal(before["targetMax"]!.GetValue<decimal>(), after["targetMax"]!.GetValue<decimal>());
    }

    [Fact]
    [Trait("Category", "Validation")]
    public async Task Measurement_NegativeValue_Returns400_AndCreatesNoRecord()
    {
        using var client = await RegisterUserAsync();

        using var response = await client.PostAsJsonAsync("/api/glucose-measurements", Measurement(value: -1.0m), TestContext.Current.CancellationToken);

        await ExpectValidationErrorAsync(response, "value", "Значение глюкозы должно быть больше нуля.");
        await ExpectNoMeasurementsAsync(client);
    }

    [Fact]
    [Trait("Category", "Validation")]
    public async Task Measurement_UnknownNumericType_Returns400_AndCreatesNoRecord()
    {
        using var client = await RegisterUserAsync();

        using var response = await client.PostAsJsonAsync("/api/glucose-measurements", Measurement(measurementType: 999), TestContext.Current.CancellationToken);

        await ExpectValidationErrorAsync(response, "measurementType", "Указан недопустимый тип замера.");
        await ExpectNoMeasurementsAsync(client);
    }

    [Fact]
    [Trait("Category", "Validation")]
    public async Task Measurement_MissingMeal_Returns400_AndCreatesNoRecord()
    {
        using var client = await RegisterUserAsync();

        using var response = await client.PostAsJsonAsync("/api/glucose-measurements", Measurement(mealId: Guid.NewGuid()), TestContext.Current.CancellationToken);

        await ExpectValidationErrorAsync(response, "mealId", "Указанный приём пищи не найден.");
        await ExpectNoMeasurementsAsync(client);
    }

    [Fact]
    [Trait("Category", "Validation")]
    public async Task Measurements_ReversedDateFilter_Returns400()
    {
        using var client = await RegisterUserAsync();

        using var response = await client.GetAsync(
            "/api/glucose-measurements" +
            "?from=2026-10-23T00:00:00Z" +
            "&to=2026-10-21T00:00:00Z",
            TestContext.Current.CancellationToken);

        await ExpectValidationErrorAsync(response, "from", "Начало периода не может быть позже окончания.");
    }

    [Theory]
    [Trait("Category", "Validation")]
    [InlineData("POST", 0, 0, "value", "Значение глюкозы должно быть больше нуля.")]
    [InlineData("PUT", 0, 0, "value", "Значение глюкозы должно быть больше нуля.")]
    [InlineData("PUT", -1, 0, "value", "Значение глюкозы должно быть больше нуля.")]
    [InlineData("PUT", 5, 999, "measurementType", "Указан недопустимый тип замера.")]
    public async Task Measurement_InvalidValues_AreRejected(string method, int value, int type, string field, string message)
    {
        using var client = await RegisterUserAsync();
        var cancellationToken = TestContext.Current.CancellationToken;
        Guid? id = method == "PUT" ? await CreateMeasurementAsync(client, Measurement()) : null;

        using var request = new HttpRequestMessage(new HttpMethod(method), id.HasValue ? $"/api/glucose-measurements/{id}" : "/api/glucose-measurements");
        request.Content = JsonContent.Create(Measurement(value: value, measurementType: type));
        using var response = await client.SendAsync(request, cancellationToken);
        await ExpectValidationErrorAsync(response, field, message);

        if (id.HasValue)
        {
            using var savedResponse = await client.GetAsync($"/api/glucose-measurements/{id}", cancellationToken);
            await ExpectStatusAsync(savedResponse, HttpStatusCode.OK);
            var saved = await ReadObjectAsync(savedResponse);
            Assert.Equal(5.6m, saved["value"]!.GetValue<decimal>());
            Assert.Equal("Fasting", saved["measurementType"]!.GetValue<string>());
        }
        else
        {
            await ExpectNoMeasurementsAsync(client);
        }
    }

    [Theory]
    [Trait("Category", "Validation")]
    [InlineData("POST", "own")]
    [InlineData("PUT", "own")]
    [InlineData("POST", "foreign")]
    [InlineData("PUT", "foreign")]
    [InlineData("PUT", "missing")]
    public async Task Measurement_MealAccess_IsCheckedBeforeSaving(string method, string mealAccess)
    {
        using var client = await RegisterUserAsync();
        var cancellationToken = TestContext.Current.CancellationToken;
        var mealId = Guid.NewGuid();

        if (mealAccess != "missing")
        {
            using var mealOwner = mealAccess == "own" ? _fixture.CreateClient() : await RegisterUserAsync();
            mealOwner.DefaultRequestHeaders.Authorization ??= client.DefaultRequestHeaders.Authorization;
            using var profileResponse = await mealOwner.GetAsync("/api/users/me", cancellationToken);
            await ExpectStatusAsync(profileResponse, HttpStatusCode.OK);
            var profile = await ReadObjectAsync(profileResponse);

            // API еды ещё нет: подготавливаем запись только в контейнерной БД.
            await using var scope = _fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Meals.Add(new Meal
            {
                Id = mealId,
                UserId = profile["id"]!.GetValue<Guid>(),
                DateTime = new DateTime(2026, 10, 22, 4, 0, 0, DateTimeKind.Utc),
                CarbsGrams = 30m,
                MealType = MealType.Breakfast,
                Items = new List<MealItem>
                {
                    new()
                    {
                        Kind = MealItemKind.ManualCarbs,
                        NameSnapshot = "Тестовые ручные углеводы",
                        CarbsGrams = 30m,
                        CalculationVersion = 1
                    }
                }
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        Guid? id = method == "PUT" ? await CreateMeasurementAsync(client, Measurement()) : null;
        using var request = new HttpRequestMessage(new HttpMethod(method), id.HasValue ? $"/api/glucose-measurements/{id}" : "/api/glucose-measurements");
        request.Content = JsonContent.Create(Measurement(value: 6.1m, mealId: mealId));
        using var response = await client.SendAsync(request, cancellationToken);

        if (mealAccess == "own")
        {
            await ExpectStatusAsync(response, method == "POST" ? HttpStatusCode.Created : HttpStatusCode.OK);
            var saved = await ReadObjectAsync(response);
            id = saved["id"]!.GetValue<Guid>();
        }
        else
        {
            await ExpectValidationErrorAsync(response, "mealId", "Указанный приём пищи не найден.");
        }

        if (id.HasValue)
        {
            using var savedResponse = await client.GetAsync($"/api/glucose-measurements/{id}", cancellationToken);
            await ExpectStatusAsync(savedResponse, HttpStatusCode.OK);
            var saved = await ReadObjectAsync(savedResponse);
            Assert.Equal(mealAccess == "own" ? 6.1m : 5.6m, saved["value"]!.GetValue<decimal>());
            if (mealAccess == "own")
                Assert.Equal(mealId, saved["mealId"]!.GetValue<Guid>());
            else
                Assert.Null(saved["mealId"]);
        }
        else
        {
            await ExpectNoMeasurementsAsync(client);
        }
    }

    [Theory]
    [InlineData("POST", "2026-10-22T00:15+03:00", "2026-10-21T21:15Z")]
    [InlineData("PUT", "2026-10-22T23:45-03:00", "2026-10-23T02:45Z")]
    [InlineData("POST", "2026-10-22T05:32:59.1234567Z", "2026-10-22T05:32Z")]
    [InlineData("PUT", "2026-10-22T05:32Z", "2026-10-22T05:32Z")]
    public async Task Measurement_DateTime_IsPersistedInUtcWithoutSeconds(string method, string input, string expected)
    {
        using var client = await RegisterUserAsync();
        Guid? id = method == "PUT" ? await CreateMeasurementAsync(client, Measurement()) : null;
        using var request = new HttpRequestMessage(new HttpMethod(method),
            id.HasValue ? $"/api/glucose-measurements/{id}" : "/api/glucose-measurements");

        request.Content = JsonContent.Create(Measurement(dateTime: input));
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        await ExpectStatusAsync(response, method == "POST" ? HttpStatusCode.Created : HttpStatusCode.OK);
        var saved = await ReadObjectAsync(response);
        Assert.Equal(expected, saved["dateTime"]!.GetValue<string>());
        id = saved["id"]!.GetValue<Guid>();

        using var readResponse = await client.GetAsync($"/api/glucose-measurements/{id}", cancellationToken: TestContext.Current.CancellationToken);
        await ExpectStatusAsync(readResponse, HttpStatusCode.OK);
        Assert.Equal(expected, (await ReadObjectAsync(readResponse))["dateTime"]!.GetValue<string>());

        await using var scope = _fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stored = await db.GlucoseMeasurements.FindAsync(new object[] { id.Value }, TestContext.Current.CancellationToken);

        Assert.NotNull(stored);
        Assert.Equal(DateTimeKind.Utc, stored.DateTime.Kind);
        Assert.Equal(0, stored.DateTime.Ticks % TimeSpan.TicksPerMinute);
    }

    [Theory]
    [InlineData("POST", "2026-10-22")]
    [InlineData("PUT", "2026-10-22T05:00")]
    [InlineData("POST", "2026-02-30T05:00Z")]
    [InlineData("PUT", "2026-10-22T25:00Z")]
    [InlineData("POST", "0001-01-01T00:00Z")]
    [InlineData("PUT", "")]
    [InlineData("POST", null)]
    [InlineData("PUT", null)]
    public async Task Measurement_InvalidDate_Returns400WithoutChangingRecords(string method, string? input)
    {
        using var client = await RegisterUserAsync();
        Guid? id = method == "PUT" ? await CreateMeasurementAsync(client, Measurement()) : null;
        var payload = JsonSerializerNode(input);
        using var request = new HttpRequestMessage(new HttpMethod(method),
            id.HasValue ? $"/api/glucose-measurements/{id}" : "/api/glucose-measurements");

        request.Content = JsonContent.Create(payload);
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        await ExpectStatusAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await ReadObjectAsync(response);
        Assert.NotEmpty(problem["errors"]!.AsObject());

        if (id.HasValue)
        {
            using var readResponse = await client.GetAsync($"/api/glucose-measurements/{id}", cancellationToken: TestContext.Current.CancellationToken);
            await ExpectStatusAsync(readResponse, HttpStatusCode.OK);
            var saved = await ReadObjectAsync(readResponse);
            Assert.Equal("2026-10-22T05:00Z", saved["dateTime"]!.GetValue<string>());
            Assert.Equal(5.6m, saved["value"]!.GetValue<decimal>());
        }
        else
        {
            await ExpectNoMeasurementsAsync(client);
        }
    }

    private static JsonObject JsonSerializerNode(string? dateTime)
    {
        var payload = new JsonObject { ["value"] = 6.1m, ["measurementType"] = "Fasting" };
        if (dateTime is not null)
            payload["dateTime"] = dateTime;
        return payload;
    }

    [Theory]
    [InlineData("from", "2026-10-22")]
    [InlineData("to", "2026-10-22T05:00")]
    [InlineData("from", "2026-02-30T05:00Z")]
    [InlineData("to", "")]
    public async Task Measurements_InvalidDateFilter_Returns400(string field, string input)
    {
        using var client = await RegisterUserAsync();
        using var response = await client.GetAsync($"/api/glucose-measurements?{field}={Uri.EscapeDataString(input)}", cancellationToken: TestContext.Current.CancellationToken);
        await ExpectValidationErrorAsync(response, field, DiabetesDiary.Serialization.UtcMinuteDateTimeConverter.ErrorMessage);
    }

    [Fact]
    public async Task Measurements_DateFilters_NormalizeOffsetsAndIncludeBothBoundaries()
    {
        using var client = await RegisterUserAsync();
        var firstId = await CreateMeasurementAsync(client, Measurement(dateTime: "2026-10-21T21:15Z"));
        var lastId = await CreateMeasurementAsync(client, Measurement(dateTime: "2026-10-21T21:16Z"));
        await CreateMeasurementAsync(client, Measurement(dateTime: "2026-10-21T21:17Z"));
        var from = Uri.EscapeDataString("2026-10-22T00:15:59+03:00");
        var to = Uri.EscapeDataString("2026-10-21T18:16-03:00");
        using var response = await client.GetAsync($"/api/glucose-measurements?from={from}&to={to}", cancellationToken: TestContext.Current.CancellationToken);
        await ExpectStatusAsync(response, HttpStatusCode.OK);
        var items = await response.Content.ReadFromJsonAsync<JsonArray>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(items);
        Assert.Equal(new[] { lastId, firstId }, items.Select(item => item!["id"]!.GetValue<Guid>()));
        Assert.Equal("2026-10-21T21:16Z", items[0]!["dateTime"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("POST", "0.01")]
    [InlineData("PUT", "0.01")]
    [InlineData("POST", "5.55")]
    [InlineData("PUT", "5.55")]
    [InlineData("POST", "1000")]
    [InlineData("PUT", "1000")]
    public async Task Measurement_UnrepresentableValue_Returns400WithoutChangingData(string method, string input)
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await RegisterUserAsync();
        Guid? id = method == "PUT" ? await CreateMeasurementAsync(client, Measurement()) : null;
        using var request = new HttpRequestMessage(new HttpMethod(method), id.HasValue ? $"/api/glucose-measurements/{id}" : "/api/glucose-measurements");
        var value = decimal.Parse(input, System.Globalization.CultureInfo.InvariantCulture);
        request.Content = JsonContent.Create(Measurement(value: value));
        using var response = await client.SendAsync(request, ct);
        var message = value > 999.9m ? "Значение глюкозы не должно превышать 999.9." : "Значение глюкозы должно содержать не более одного знака после запятой.";
        await ExpectValidationErrorAsync(response, "value", message);
        if (id.HasValue)
        {
            using var savedResponse = await client.GetAsync($"/api/glucose-measurements/{id}", ct);
            await ExpectStatusAsync(savedResponse, HttpStatusCode.OK);
            var saved = await ReadObjectAsync(savedResponse);
            Assert.Equal(5.6m, saved["value"]!.GetValue<decimal>());
        }
        else
        {
            await ExpectNoMeasurementsAsync(client);
        }
    }

    [Theory]
    [InlineData("POST", "0.1")]
    [InlineData("PUT", "0.1")]
    [InlineData("POST", "999.9")]
    [InlineData("PUT", "999.9")]
    [InlineData("POST", "5.50")]
    [InlineData("PUT", "5.50")]
    public async Task Measurement_RepresentableValue_PreservesValueAfterReading(string method, string input)
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await RegisterUserAsync();
        Guid? id = method == "PUT" ? await CreateMeasurementAsync(client, Measurement()) : null;
        using var request = new HttpRequestMessage(new HttpMethod(method), id.HasValue ? $"/api/glucose-measurements/{id}" : "/api/glucose-measurements");
        var value = decimal.Parse(input, System.Globalization.CultureInfo.InvariantCulture);
        request.Content = JsonContent.Create(Measurement(value: value));
        using var response = await client.SendAsync(request, ct);
        await ExpectStatusAsync(response, method == "POST" ? HttpStatusCode.Created : HttpStatusCode.OK);
        var result = await ReadObjectAsync(response);
        Assert.Equal(value, result["value"]!.GetValue<decimal>());
        id = result["id"]!.GetValue<Guid>();
        using var savedResponse = await client.GetAsync($"/api/glucose-measurements/{id}", ct);
        await ExpectStatusAsync(savedResponse, HttpStatusCode.OK);
        var saved = await ReadObjectAsync(savedResponse);
        Assert.Equal(value, saved["value"]!.GetValue<decimal>());
    }

    private static async Task<JsonObject> ExpectValidationErrorAsync(HttpResponseMessage response, string field, string message)
    {
        await ExpectStatusAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await ReadObjectAsync(response);
        Assert.Equal("Ошибка проверки данных.", problem["title"]!.GetValue<string>());
        Assert.Equal(400, problem["status"]!.GetValue<int>());
        var messages = problem["errors"]?[field] as JsonArray;
        Assert.NotNull(messages);
        Assert.Contains(message, messages.Select(item => item!.GetValue<string>()));

        return problem;
    }

    private static async Task ExpectNoMeasurementsAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/glucose-measurements", TestContext.Current.CancellationToken);
        await ExpectStatusAsync(response, HttpStatusCode.OK);

        var items = await response.Content.ReadFromJsonAsync<JsonArray>(TestContext.Current.CancellationToken);

        Assert.NotNull(items);
        Assert.Empty(items);
    }
}
