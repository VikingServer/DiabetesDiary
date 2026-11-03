using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using DiabetesDiary.Domain.Enums;
using DiabetesDiary.Dtos.Meals;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class MealRequestTests : IClassFixture<MealRequestFixture>
{
    private readonly JsonSerializerOptions _options;

    public MealRequestTests(MealRequestFixture fixture) => _options = fixture.JsonOptions;

    [Fact]
    public void MixedRequest_ParsesKindsAndUtc_WithoutDependingOnPropertyOrder()
    {
        var body = ValidBody();
        // kind намеренно стоит последним: порядок полей JSON не должен влиять на результат.
        var productJson = Target(body, "product");
        productJson.Remove("kind");
        productJson["kind"] = "Product";
        var manualJson = Target(body, "manual");
        manualJson.Remove("kind");
        manualJson["kind"] = "ManualCarbs";

        var request = Read(body);

        Assert.Empty(Errors(request));
        Assert.Equal(new DateTime(2026, 10, 30, 12, 0, 0, DateTimeKind.Utc), request.DateTime);
        Assert.Equal(DateTimeKind.Utc, request.DateTime.Kind);
        Assert.Equal(MealType.Lunch, request.MealType);
        Assert.Null(request.Description);
        Assert.Equal(2, request.Items!.Count);
        
        var product = Assert.IsType<CreateProductMealItemRequest>(request.Items[0]);
        Assert.Equal(Guid.Parse("11111111-1111-1111-1111-111111111111"), product.FoodProductId);
        Assert.Equal(125.50m, product.WeightGrams);
        
        var manual = Assert.IsType<CreateManualCarbsMealItemRequest>(request.Items[1]);
        Assert.Equal("Углеводы с упаковки", manual.Name);
        Assert.Equal(0m, manual.CarbsGrams);
    }

    [Fact]
    public void ValidBoundaries_AreAccepted()
    {
        var body = ValidBody();
        body["description"] = new string('А', 500);
        Target(body, "product")["weightGrams"] = 5000m;
        Target(body, "manual")["name"] = new string('А', 200);
        Target(body, "manual")["carbsGrams"] = 1000m;
        
        Assert.Empty(Errors(Read(body)));

        Target(body, "product")["weightGrams"] = 0.01m;
        Assert.Empty(Errors(Read(body)));
    }

    [Theory]
    [InlineData("root", "dateTime")]
    [InlineData("root", "mealType")]
    [InlineData("root", "items")]
    [InlineData("product", "foodProductId")]
    [InlineData("product", "weightGrams")]
    [InlineData("manual", "name")]
    [InlineData("manual", "carbsGrams")]
    public void MissingRequiredProperty_IsRejectedDuringDeserialization(string target, string property)
    {
        var body = ValidBody();
        Target(body, target).Remove(property);

        Assert.Throws<JsonException>(() => Read(body));
    }

    [Theory]
    [InlineData("root", "userId", "null")]
    [InlineData("root", "carbsGrams", "10")]
    [InlineData("root", "carbsGramsPerBreadUnit", "12")]
    [InlineData("product", "id", "null")]
    [InlineData("product", "snapshotCreatedAt", "null")]
    [InlineData("product", "calculationVersion", "1")]
    [InlineData("product", "carbsGrams", "null")]
    [InlineData("product", "name", "\"Подмена названия\"")]
    [InlineData("manual", "weightGrams", "null")]
    [InlineData("manual", "foodProductId", "\"11111111-1111-1111-1111-111111111111\"")]
    public void ServerAndOtherKindProperties_AreRejectedEvenWhenNull(string target, string property, string value)
    {
        var body = ValidBody();
        Target(body, target)[property] = JsonNode.Parse(value);

        Assert.Throws<JsonException>(() => Read(body));
    }

    [Theory]
    [InlineData("\"RecipePortion\"")]
    [InlineData("\"Unknown\"")]
    [InlineData("null")]
    public void UnsupportedKind_IsRejected(string kind)
    {
        var body = ValidBody();
        Target(body, "product")["kind"] = JsonNode.Parse(kind);

        Assert.Throws<JsonException>(() => Read(body));
    }

    [Theory]
    [InlineData("2026-10-30T15:00")]
    [InlineData("2026-10-30")]
    [InlineData("incorrect-date")]
    public void MissingTimezoneOrInvalidDate_IsRejected(string date)
    {
        var body = ValidBody();
        body["dateTime"] = date;

        Assert.Throws<JsonException>(() => Read(body));
    }

    [Theory]
    [InlineData("root", "mealType", "999", "mealType")]
    [InlineData("product", "foodProductId", "\"00000000-0000-0000-0000-000000000000\"", "items[0].foodProductId")]
    [InlineData("product", "weightGrams", "0", "items[0].weightGrams")]
    [InlineData("product", "weightGrams", "5000.01", "items[0].weightGrams")]
    [InlineData("product", "weightGrams", "12.345", "items[0].weightGrams")]
    [InlineData("manual", "name", "null", "items[1].name")]
    [InlineData("manual", "name", "\"   \"", "items[1].name")]
    [InlineData("manual", "carbsGrams", "-0.01", "items[1].carbsGrams")]
    [InlineData("manual", "carbsGrams", "1000.01", "items[1].carbsGrams")]
    [InlineData("manual", "carbsGrams", "0.001", "items[1].carbsGrams")]
    public void InvalidValues_ReportTheExactField(string target, string property, string value, string field)
    {
        var body = ValidBody();
        Target(body, target)[property] = JsonNode.Parse(value);

        AssertFieldError(Read(body), field);
    }

    [Fact]
    public void ExcessTextLengths_ReportBothFields()
    {
        var body = ValidBody();
        body["description"] = new string('А', 501);
        Target(body, "manual")["name"] = new string('А', 201);

        var fields = Errors(Read(body)).SelectMany(e => e.MemberNames).ToArray();
        Assert.Equal(new[] { "description", "items[1].name" }, fields);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void ItemCount_IsValidated(int count, bool valid)
    {
        var body = ValidBody();
        var manual = Target(body, "manual").DeepClone();
        var items = new JsonArray();
        for (var index = 0; index < count; index++)
            items.Add(manual.DeepClone());
        
        body["items"] = items;

        if (valid)
            Assert.Empty(Errors(Read(body)));
        else
            AssertFieldError(Read(body), "items");
    }

    [Fact]
    public void NullCollectionAndNullItem_AreRejectedWithFieldErrors()
    {
        var body = ValidBody();
        body["items"] = null;
        AssertFieldError(Read(body), "items");

        body["items"] = new JsonArray((JsonNode?)null);
        AssertFieldError(Read(body), "items[0]");
    }

    [Fact]
    public void MissingKind_IsReportedAsValidationError()
    {
        var body = ValidBody();
        body["items"] = new JsonArray(new JsonObject());

        AssertFieldError(Read(body), "items[0].kind");
    }

    private CreateMealRequest Read(JsonObject body) => JsonSerializer.Deserialize<CreateMealRequest>(body.ToJsonString(), _options)!;

    private static List<ValidationResult> Errors(CreateMealRequest request)
    {
        var errors = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), errors, validateAllProperties: true);
        
        return errors;
    }

    private static void AssertFieldError(CreateMealRequest request, string field)
    {
        var error = Assert.Single(Errors(request));
        
        Assert.Equal(field, Assert.Single(error.MemberNames));
        Assert.False(string.IsNullOrWhiteSpace(error.ErrorMessage));
    }

    private static JsonObject Target(JsonObject body, string target) => target switch
    {
        "root" => body,
        "product" => body["items"]![0]!.AsObject(),
        "manual" => body["items"]![1]!.AsObject(),
        _ => throw new ArgumentOutOfRangeException(nameof(target))
    };

    private static JsonObject ValidBody() => JsonSerializer.SerializeToNode(new
    {
        dateTime = "2026-10-30T15:00:59+03:00",
        mealType = "Lunch",
        items = new object[]
        {
            new { kind = "Product", foodProductId = "11111111-1111-1111-1111-111111111111", weightGrams = 125.50m },
            new { kind = "ManualCarbs", name = "Углеводы с упаковки", carbsGrams = 0m }
        }
    })!.AsObject();
}

public sealed class MealRequestFixture : IDisposable
{
    private readonly ApiFactory _factory = new("Host=localhost;Database=unused_dto_tests;Username=unused;Password=unused");

    public JsonSerializerOptions JsonOptions => _factory.Services
        .GetRequiredService<IOptions<Microsoft.AspNetCore.Mvc.JsonOptions>>().Value.JsonSerializerOptions;

    public void Dispose() => _factory.Dispose();
}
