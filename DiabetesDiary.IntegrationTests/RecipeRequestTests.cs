using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using DiabetesDiary.Dtos.Recipes;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class RecipeRequestTests : IClassFixture<MealRequestFixture>
{
    private readonly JsonSerializerOptions _options;

    public RecipeRequestTests(MealRequestFixture fixture) => _options = fixture.JsonOptions;

    [Theory]
    [InlineData("0.01")]
    [InlineData("100000")]
    [InlineData("123.45")]
    [InlineData("123.4500")]
    public void ValidWeightsAndNameBoundary_AreAccepted(string input)
    {
        var weight = decimal.Parse(input, CultureInfo.InvariantCulture);
        var request = new CreateRecipeRequest(new string('А', 200), weight, new[] { new CreateRecipeIngredientRequest(Guid.NewGuid(), weight) });
        Assert.Empty(Errors(request));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-0.01")]
    [InlineData("100000.01")]
    [InlineData("0.001")]
    [InlineData("12.345")]
    [InlineData("79228162514264337593543950335")]
    public void InvalidWeight_ReportsRootAndIngredientFields(string input)
    {
        var weight = decimal.Parse(input, CultureInfo.InvariantCulture);
        var request = new CreateRecipeRequest("Рецепт", weight, new[] { new CreateRecipeIngredientRequest(Guid.NewGuid(), weight) });
        var fields = Errors(request).SelectMany(error => error.MemberNames).OrderBy(field => field).ToArray();
        Assert.Equal(new[] { "finishedWeightGrams", "ingredients[0].weightGrams" }, fields);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t\r\n")]
    public void BlankName_IsRejected(string? name)
    {
        AssertField(Read(ValidBody()) with { Name = name }, "name");
    }

    [Fact]
    public void ExcessNameLength_IsRejected()
    {
        AssertField(Read(ValidBody()) with { Name = new string('А', 201) }, "name");
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(200, true)]
    [InlineData(201, false)]
    public void IngredientCount_IsValidated(int count, bool valid)
    {
        var row = new CreateRecipeIngredientRequest(Guid.NewGuid(), 100m);
        var request = new CreateRecipeRequest("Рецепт", 500m, Enumerable.Repeat<CreateRecipeIngredientRequest?>(row, count).ToArray());
        if (valid)
            Assert.Empty(Errors(request));
        else
            AssertField(request, "ingredients");
    }

    [Fact]
    public void NullCompositionAndNullRow_ReturnFieldErrors()
    {
        var request = Read(ValidBody());
        AssertField(request with { Ingredients = null }, "ingredients");
        AssertField(request with { Ingredients = new CreateRecipeIngredientRequest?[] { request.Ingredients![0], null } }, "ingredients[1]");
    }

    [Fact]
    public void EmptyProductId_ReturnsIndexedFieldError()
    {
        var body = ValidBody();
        Target(body, "ingredient")["foodProductId"] = Guid.Empty.ToString();
        AssertField(Read(body), "ingredients[0].foodProductId");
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
    [InlineData("root", "id")]
    [InlineData("root", "isArchived")]
    [InlineData("root", "unknownField")]
    [InlineData("ingredient", "id")]
    [InlineData("ingredient", "productNameSnapshot")]
    [InlineData("ingredient", "carbsPer100GramsSnapshot")]
    public void ServerAndUnknownProperties_AreRejectedEvenWhenNull(string target, string property)
    {
        var body = ValidBody();
        Target(body, target)[property] = null;
        Assert.Throws<JsonException>(() => Read(body));
    }

    [Theory]
    [InlineData("root", "finishedWeightGrams", "null")]
    [InlineData("ingredient", "weightGrams", "null")]
    [InlineData("ingredient", "foodProductId", "null")]
    [InlineData("ingredient", "foodProductId", "\"invalid-guid\"")]
    public void InvalidJsonValues_AreRejected(string target, string property, string value)
    {
        var body = ValidBody();
        Target(body, target)[property] = JsonNode.Parse(value);
        Assert.Throws<JsonException>(() => Read(body));
    }

    private CreateRecipeRequest Read(JsonObject body) => JsonSerializer.Deserialize<CreateRecipeRequest>(body.ToJsonString(), _options)!;

    private static List<ValidationResult> Errors(CreateRecipeRequest request) => request.Validate(new ValidationContext(request)).ToList();

    private static void AssertField(CreateRecipeRequest request, string field)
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
