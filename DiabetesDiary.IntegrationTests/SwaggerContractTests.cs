using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class SwaggerContractTests
{
    [Theory]
    [InlineData("CreateRecipePortionMealItemRequest")]
    [InlineData("UpdateRecipePortionMealItemRequest")]
    public async Task RecipePortionOutput_IsOptionalButNotNullable(string schemaName)
    {
        using var factory = new ApiFactory("Host=localhost;Database=unused_swagger_tests;Username=unused;Password=unused");
        using var client = factory.CreateClient();
        var document = await client.GetFromJsonAsync<JsonElement>("/swagger/v1/swagger.json", TestContext.Current.CancellationToken);
        var schema = document.GetProperty("components").GetProperty("schemas").GetProperty(schemaName);
        var output = schema.GetProperty("properties").GetProperty("finishedWeightGrams");
        Assert.False(output.TryGetProperty("nullable", out var nullable) && nullable.GetBoolean());
        Assert.DoesNotContain(schema.GetProperty("required").EnumerateArray(), p => p.GetString() == "finishedWeightGrams");
    }
}
