using System.Reflection;
using System.Text.Json.Serialization;
using DiabetesDiary.Dtos.Meals;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace DiabetesDiary.Swagger;

public sealed class MealItemSchemaFilter : ISchemaFilter
{
    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        var type = context.Type;

        if (IsMealItemBase(type))
        {
            ConfigureBaseSchema(schema, context);
            return;
        }

        var baseType = type.BaseType;

        if (baseType is null || !IsMealItemBase(baseType))
            return;

        var derivedType = baseType.GetCustomAttributes<JsonDerivedTypeAttribute>().Single(attribute => attribute.DerivedType == type);

        if (derivedType.TypeDiscriminator is not string kind)
            return;

        schema.Properties["kind"] = new OpenApiSchema
        {
            Type = "string",
            Enum = new List<IOpenApiAny> { new OpenApiString(kind) }
        };

        schema.Required.Add("kind");

        if (type == typeof(CreateRecipePortionMealItemRequest)
            || type == typeof(UpdateRecipePortionMealItemRequest))
            schema.Properties["finishedWeightGrams"].Nullable = false;
    }

    private static void ConfigureBaseSchema(OpenApiSchema schema, SchemaFilterContext context)
    {
        var discriminatorName = context.Type.GetCustomAttribute<JsonPolymorphicAttribute>()!.TypeDiscriminatorPropertyName!;

        schema.Type = null;
        schema.Properties.Clear();
        schema.Required.Clear();
        schema.AdditionalProperties = null;
        schema.AdditionalPropertiesAllowed = true;
        schema.OneOf = new List<OpenApiSchema>();
        schema.Discriminator = new OpenApiDiscriminator
        {
            PropertyName = discriminatorName,
            Mapping = new Dictionary<string, string>()
        };

        foreach (var attribute in context.Type.GetCustomAttributes<JsonDerivedTypeAttribute>())
        {
            if (attribute.TypeDiscriminator is not string kind)
                continue;

            var derivedSchema = context.SchemaGenerator.GenerateSchema(
                attribute.DerivedType, context.SchemaRepository);

            var schemaId = derivedSchema.Reference?.Id ?? throw new InvalidOperationException("Expected a schema reference for a meal entry.");

            schema.OneOf.Add(derivedSchema);
            schema.Discriminator.Mapping.Add(kind, $"#/components/schemas/{schemaId}");
        }
    }

    private static bool IsMealItemBase(Type type) => type == typeof(CreateMealItemRequest) || type == typeof(UpdateMealItemRequest);
}
