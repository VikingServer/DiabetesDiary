using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using DiabetesDiary.Dtos.Recipes;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class UpdateRecipeRequestTests : IClassFixture<MealRequestFixture>
{
    private readonly JsonSerializerOptions _options;

    public UpdateRecipeRequestTests(MealRequestFixture fixture) => _options = fixture.JsonOptions;

    [Fact]
    public void MixedExistingAndNewRows_PreserveIdsAndAcceptOptionalId()
    {
        var body = ValidBody();
        var id = Guid.NewGuid();
        var row = body["ingredients"]![0]!.AsObject();
        row["id"] = id.ToString();
        var added = row.DeepClone().AsObject();
        added.Remove("id");
        body["ingredients"]!.AsArray().Add(added);
        var request = Read(body);
        Assert.Empty(Errors(request));
        Assert.Equal(id, request.Ingredients![0]!.Id);
        Assert.Null(request.Ingredients[1]!.Id);
        // Явный null также обозначает новую строку, как в API Meal.
        added["id"] = null;
        Assert.Empty(Errors(Read(body)));
        Assert.Null(Read(body).Ingredients![1]!.Id);
    }

    [Theory]
    [InlineData(false, "ingredients[1].id")]
    [InlineData(true, "ingredients[0].id")]
    public void DuplicateOrEmptyId_IsRejectedAtExactIndex(bool empty, string field)
    {
        var id = empty ? Guid.Empty : Guid.NewGuid();
        var row = new UpdateRecipeIngredientRequest(Guid.NewGuid(), 100m, id);
        var rows = empty ? new[] { row } : new[] { row, row with { WeightGrams = 200m } };
        AssertField(new UpdateRecipeRequest("Рецепт", 500m, rows), field);
    }

    [Theory]
    [InlineData("0.01", true)]
    [InlineData("100000", true)]
    [InlineData("123.4500", true)]
    [InlineData("0", false)]
    [InlineData("-0.01", false)]
    [InlineData("100000.01", false)]
    [InlineData("12.345", false)]
    public void RootAndRowWeights_UseCommonRangeAndPrecisionRules(string input, bool valid)
    {
        var weight = decimal.Parse(input, CultureInfo.InvariantCulture);
        var request = new UpdateRecipeRequest("Рецепт", weight, new[] { new UpdateRecipeIngredientRequest(Guid.NewGuid(), weight, Guid.NewGuid()) });
        var errors = Errors(request);
        if (valid)
            Assert.Empty(errors);
        else
            Assert.Equal(new[] { "finishedWeightGrams", "ingredients[0].weightGrams" }, errors.SelectMany(e => e.MemberNames).OrderBy(f => f));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(200, true)]
    [InlineData(201, false)]
    public void IngredientCount_IsValidated(int count, bool valid)
    {
        var rows = Enumerable.Range(0, count).Select(_ => new UpdateRecipeIngredientRequest(Guid.NewGuid(), 100m)).ToArray();
        var request = new UpdateRecipeRequest("Рецепт", 500m, rows);
        if (valid)
            Assert.Empty(Errors(request));
        else
            AssertField(request, "ingredients");
    }

    [Fact]
    public void NullRowsAndInvalidCommonFields_ReturnValidationErrors()
    {
        var request = Read(ValidBody());
        AssertField(request with { Ingredients = null }, "ingredients");
        AssertField(request with { Ingredients = new UpdateRecipeIngredientRequest?[] { request.Ingredients![0], null } }, "ingredients[1]");
        AssertField(request with { Name = null }, "name");
        AssertField(request with { Name = " \t" }, "name");
        AssertField(request with { Name = new string('А', 201) }, "name");
        Assert.Empty(Errors(request with { Name = new string('А', 200) }));
        AssertField(request with { Ingredients = new[] { request.Ingredients![0]! with { FoodProductId = Guid.Empty } } }, "ingredients[0].foodProductId");
    }

    [Theory]
    [InlineData("root", "name")]
    [InlineData("root", "finishedWeightGrams")]
    [InlineData("root", "ingredients")]
    [InlineData("ingredient", "foodProductId")]
    [InlineData("ingredient", "weightGrams")]
    public void MissingRequiredProperty_IsRejected(string target, string property)
    {
        var body = ValidBody();
        Target(body, target).Remove(property);
        Assert.Throws<JsonException>(() => Read(body));
    }

    [Theory]
    [InlineData("root", "userId")]
    [InlineData("root", "isArchived")]
    [InlineData("ingredient", "productNameSnapshot")]
    [InlineData("ingredient", "carbsPer100GramsSnapshot")]
    public void ServerFields_AreRejectedEvenWhenNull(string target, string property)
    {
        var body = ValidBody();
        Target(body, target)[property] = null;
        Assert.Throws<JsonException>(() => Read(body));
    }

    [Fact]
    public void MalformedId_IsRejectedDuringDeserialization()
    {
        var body = ValidBody();
        Target(body, "ingredient")["id"] = "invalid-guid";
        Assert.Throws<JsonException>(() => Read(body));
    }

    private UpdateRecipeRequest Read(JsonObject body) => JsonSerializer.Deserialize<UpdateRecipeRequest>(body.ToJsonString(), _options)!;

    private static List<ValidationResult> Errors(UpdateRecipeRequest request) => request.Validate(new ValidationContext(request)).ToList();

    private static void AssertField(UpdateRecipeRequest request, string field)
    {
        var error = Assert.Single(Errors(request));
        Assert.Equal(field, Assert.Single(error.MemberNames));
        Assert.False(string.IsNullOrWhiteSpace(error.ErrorMessage));
    }

    private static JsonObject Target(JsonObject body, string target) => target == "root" ? body : body["ingredients"]![0]!.AsObject();

    private static JsonObject ValidBody() => JsonSerializer.SerializeToNode(new
    {
        name = "Тестовый рецепт", finishedWeightGrams = 500m,
        ingredients = new[] { new { foodProductId = Guid.NewGuid(), weightGrams = 100m } }
    })!.AsObject();
}
