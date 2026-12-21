using System.Text.Json;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace DiabetesDiary.Swagger;

public sealed class NutritionOperationFilter : IOperationFilter
{
    private const string ProductId = "11111111-1111-4111-8111-111111111111";
    private const string RecipeId = "22222222-2222-4222-8222-222222222222";
    private const string ItemId = "33333333-3333-4333-8333-333333333333";

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var controller = context.MethodInfo.DeclaringType?.Name;
        var method = context.ApiDescription.HttpMethod;

        if (controller is not ("MealsController" or "RecipesController" or "FoodProductsController"))
            return;

        operation.Description = """
            Nutrition values and weights accept at most two decimal places.
            Calculated carbohydrates and bread units are rounded to two decimal
            places using MidpointRounding.AwayFromZero. One bread unit (XE)
            equals 12 g of carbohydrates.

            Dates require a time zone and are stored in UTC at minute precision.
            Validation errors return HTTP 400 with application/problem+json.
            """;

        if (controller is "RecipesController" or "FoodProductsController")
        {
            operation.Description += """
                Archiving prevents a source from being used in new entries.
                Existing snapshots are preserved. Lists exclude archived sources
                unless includeArchived=true is supplied.
                """;
        }

        if (controller == "MealsController")
        {
            operation.Description += """
                Entry kinds: Product, ManualCarbs, RecipePortion.
                Saved snapshots are not automatically refreshed from the catalog
                or recipe. SnapshotCreatedAt is set by the server.

                Recipe portion responses include recipeId,
                finishedWeightGramsSnapshot and recipeIngredients.
                Ingredient snapshot weights describe the entire recipe.
                """;
        }

        if (method == "PUT" && controller is "MealsController" or "RecipesController")
        {
            operation.Description += """
                PUT replaces the composition: entries with id update existing
                entries, entries without id are added, and omitted entries are
                removed. An existing entry cannot switch its source.
                The request is rejected without partial changes if validation fails.
                """;
        }

        if (operation.RequestBody is null || !operation.RequestBody.Content.TryGetValue("application/json", out var mediaType))
            return;

        if (method is not ("POST" or "PUT"))
            return;

        var update = method == "PUT";

        switch (controller)
        {
            case "FoodProductsController":
                AddExample(mediaType, "Product", "Create or update a personal product",
                    new
                    {
                        name = "Example product",
                        carbsPer100Grams = 20m,
                        source = "Product label"
                    });
                break;

            case "RecipesController":
                object ingredient = update
                    ? new { id = ItemId, foodProductId = ProductId, weightGrams = 200m }
                    : new { foodProductId = ProductId, weightGrams = 200m };

                AddExample(mediaType, "Recipe", "Recipe with one ingredient",
                    new
                    {
                        name = "Example recipe",
                        finishedWeightGrams = 600m,
                        ingredients = new[] { ingredient }
                    });
                break;

            case "MealsController":
                AddMealExamples(mediaType, update);

                if (update)
                {
                    operation.Description += """
                        Existing recipe portions allow correction of weightGrams
                        and finishedWeightGrams. Recalculation uses saved ingredients
                        and the stored calculation version. Omit finishedWeightGrams
                        to keep the saved output; explicit null is rejected.
                        Ingredient snapshots and snapshotCreatedAt remain unchanged.
                        """;
                }
                else
                {
                    operation.Description += """
                        For a new recipe portion, omit finishedWeightGrams to use
                        the recipe output, or supply the actual finished dish weight.
                        Explicit null is rejected.
                        """;
                }

                break;
        }
    }

    private static void AddMealExamples(OpenApiMediaType mediaType, bool update)
    {
        object manual = update
            ? new { kind = "ManualCarbs", id = ItemId, name = "Manual entry", carbsGrams = 24m }
            : new { kind = "ManualCarbs", name = "Manual entry", carbsGrams = 24m };

        object product = update
            ? new { kind = "Product", id = ItemId, foodProductId = ProductId, weightGrams = 150m }
            : new { kind = "Product", foodProductId = ProductId, weightGrams = 150m };

        object portion = update
            ? new { kind = "RecipePortion", id = ItemId, recipeId = RecipeId, weightGrams = 150m, finishedWeightGrams = 300m }
            : new { kind = "RecipePortion", recipeId = RecipeId, weightGrams = 150m, finishedWeightGrams = 300m };

        AddExample(mediaType, "ManualCarbs", "Manually entered carbohydrates", Meal(manual));
        AddExample(mediaType, "Product", "Product entry", Meal(product));
        AddExample(mediaType, "RecipePortion", update ? "Correct the saved portion output" : "Portion with an explicit output", Meal(portion));
    }

    private static object Meal(object item) => new
    {
        dateTime = "2026-11-01T12:30Z",
        mealType = "Lunch",
        description = "Example meal",
        items = new[] { item }
    };

    private static void AddExample(
        OpenApiMediaType mediaType, string name, string summary, object body)
    {
        mediaType.Examples[name] = new OpenApiExample
        {
            Summary = summary,
            Description = """
                IDs are illustrative. Replace source IDs with available records.
                For PUT, use IDs belonging to the entry being updated.
                The example contains the complete replacement composition.
                """,
            Value = OpenApiAnyFactory.CreateFromJson(JsonSerializer.Serialize(body))
        };
    }
}