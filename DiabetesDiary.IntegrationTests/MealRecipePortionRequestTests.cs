using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using DiabetesDiary.Dtos.Meals;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class MealRecipePortionRequestTests : IClassFixture<MealRequestFixture>
{
    private readonly JsonSerializerOptions _options;

    public MealRecipePortionRequestTests(MealRequestFixture fixture) => _options = fixture.JsonOptions;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FinishedWeight_DistinguishesOmittedNullAndNumber(bool update)
    {
        var body = Body(update);
        Assert.Empty(Errors(Read(body, update)));
        Row(body)["finishedWeightGrams"] = null;
        AssertField(Read(body, update), "items[0].finishedWeightGrams");
        Row(body)["finishedWeightGrams"] = 600m;
        var request = Read(body, update);
        Assert.Empty(Errors(request));
        if (request is CreateMealRequest create)
            Assert.Equal(600m, Assert.IsType<CreateRecipePortionMealItemRequest>(create.Items![0]).FinishedWeightGrams);
        else
            Assert.Equal(600m, Assert.IsType<UpdateRecipePortionMealItemRequest>(Assert.IsType<UpdateMealRequest>(request).Items![0]).FinishedWeightGrams);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OmittedFinishedWeight_RemainsOmittedAfterSerialization(bool update)
    {
        var request = Read(Body(update), update);
        var serialized = JsonSerializer.SerializeToNode(request, request.GetType(), _options)!.AsObject();
        Assert.False(Row(serialized).ContainsKey("finishedWeightGrams"));
        Assert.Empty(Errors(Read(serialized, update)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MixedItems_ParseAndValidateWithoutDependingOnKindPosition(bool update)
    {
        var body = Body(update);
        var row = Row(body);
        row.Remove("kind");
        row["kind"] = "RecipePortion";
        body["items"]!.AsArray().Add(new JsonObject { ["kind"] = "ManualCarbs", ["name"] = "Ручная строка", ["carbsGrams"] = 0m });
        body["items"]!.AsArray().Add(new JsonObject { ["kind"] = "Product", ["foodProductId"] = Guid.NewGuid().ToString(), ["weightGrams"] = 100m });
        var request = Read(body, update);
        Assert.Empty(Errors(request));
        if (request is CreateMealRequest create)
        {
            Assert.Equal(3, create.Items!.Count);
            Assert.IsType<CreateRecipePortionMealItemRequest>(create.Items[0]);
        }
        else
        {
            var put = Assert.IsType<UpdateMealRequest>(request);
            Assert.Equal(3, put.Items!.Count);
            Assert.Equal(Guid.Parse(Row(body)["id"]!.GetValue<string>()), Assert.IsType<UpdateRecipePortionMealItemRequest>(put.Items[0]).Id);
        }
    }

    public static IEnumerable<object[]> InvalidValues()
    {
        var cases = new[]
        {
            ("recipeId", "\"00000000-0000-0000-0000-000000000000\"", "recipeId"),
            ("weightGrams", "0", "weightGrams"),
            ("weightGrams", "-1", "weightGrams"),
            ("weightGrams", "5000.01", "weightGrams"),
            ("weightGrams", "0.001", "weightGrams"),
            ("finishedWeightGrams", "0", "finishedWeightGrams"),
            ("finishedWeightGrams", "-1", "finishedWeightGrams"),
            ("finishedWeightGrams", "100000.01", "finishedWeightGrams"),
            ("finishedWeightGrams", "600.001", "finishedWeightGrams"),
            ("finishedWeightGrams", "100", "weightGrams")
        };
        foreach (var update in new[] { false, true })
            foreach (var (property, json, field) in cases)
                yield return new object[] { update, property, json, $"items[0].{field}" };
    }

    [Theory]
    [MemberData(nameof(InvalidValues))]
    public void InvalidValue_ReportsIndexedField(bool update, string property, string json, string field)
    {
        var body = Body(update);
        Row(body)[property] = JsonNode.Parse(json);
        AssertField(Read(body, update), field);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BoundaryWeightsAndPrecision_AreAccepted(bool update)
    {
        var body = Body(update);
        foreach (var (weight, finished) in new[] { (0.01m, 0.01m), (5000m, 100000m), (150.2500m, 600.5000m) })
        {
            Row(body)["weightGrams"] = weight;
            Row(body)["finishedWeightGrams"] = finished;
            Assert.Empty(Errors(Read(body, update)));
        }
    }

    [Theory]
    [InlineData("recipeId")]
    [InlineData("weightGrams")]
    public void MissingRequiredProperty_IsRejectedForCreateAndUpdate(string property)
    {
        foreach (var update in new[] { false, true })
        {
            var body = Body(update);
            Row(body).Remove(property);
            Assert.Throws<JsonException>(() => Read(body, update));
        }
    }

    [Theory]
    [InlineData("foodProductId")]
    [InlineData("carbsPer100GramsSnapshot")]
    [InlineData("finishedWeightGramsSnapshot")]
    [InlineData("snapshotCreatedAt")]
    [InlineData("recipeIngredients")]
    [InlineData("hasFinishedWeightGrams")]
    public void ServerAndOtherKindFields_AreRejectedEvenWhenNull(string property)
    {
        foreach (var update in new[] { false, true })
        {
            var body = Body(update);
            Row(body)[property] = null;
            Assert.Throws<JsonException>(() => Read(body, update));
        }
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"invalid\"")]
    [InlineData("{}")]
    public void InvalidWeightJson_IsRejected(string json)
    {
        foreach (var update in new[] { false, true })
        {
            var body = Body(update);
            Row(body)["weightGrams"] = JsonNode.Parse(json);
            Assert.Throws<JsonException>(() => Read(body, update));
        }
    }

    private IValidatableObject Read(JsonObject body, bool update) => update
        ? JsonSerializer.Deserialize<UpdateMealRequest>(body.ToJsonString(), _options)!
        : JsonSerializer.Deserialize<CreateMealRequest>(body.ToJsonString(), _options)!;

    private static List<ValidationResult> Errors(IValidatableObject request) => request.Validate(new ValidationContext(request)).ToList();

    private static void AssertField(IValidatableObject request, string field)
    {
        var error = Assert.Single(Errors(request));
        Assert.Equal(field, Assert.Single(error.MemberNames));
    }

    private static JsonObject Row(JsonObject body) => body["items"]![0]!.AsObject();

    private static JsonObject Body(bool update)
    {
        var body = JsonSerializer.SerializeToNode(new
        {
            dateTime = "2026-11-21T12:30Z", mealType = "Lunch",
            items = new[] { new { kind = "RecipePortion", recipeId = Guid.NewGuid(), weightGrams = 150m } }
        })!.AsObject();
        if (update)
            Row(body)["id"] = Guid.NewGuid().ToString();
        return body;
    }
}
