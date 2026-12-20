using System.ComponentModel.DataAnnotations;
using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Interfaces;
using DiabetesDiary.Dtos.Recipes;
using DiabetesDiary.Validation;

namespace DiabetesDiary.Services;

public class RecipeService : IRecipeService
{
    private readonly IRecipeRepository _recipeRepository;
    private readonly IFoodProductRepository _foodProductRepository;
    private sealed record IngredientChange(RecipeIngredient Ingredient, decimal WeightGrams);

    public RecipeService(IRecipeRepository recipeRepository, IFoodProductRepository foodProductRepository)
    {
        _recipeRepository = recipeRepository;
        _foodProductRepository = foodProductRepository;
    }

    public async Task<RecipeResponse> CreateAsync(Guid userId, CreateRecipeRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var error = RecipeValidator.Validate(request).FirstOrDefault();

        if (error is not null)
            throw new ValidationException(error, validatingAttribute: null, value: null);

        var recipe = new Recipe
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Name = request.Name!.Trim(),
            FinishedWeightGrams = request.FinishedWeightGrams,
            IsArchived = false
        };

        var ingredients = request.Ingredients!;

        for (var index = 0; index < ingredients.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var ingredient = ingredients[index]!;
            var field = $"ingredients[{index}].foodProductId";

            var row = await BuildIngredientAsync(
                recipe.Id, userId, ingredient.FoodProductId,
                ingredient.WeightGrams, field, cancellationToken);

            recipe.Ingredients.Add(row);
        }

        await _recipeRepository.AddAsync(recipe, cancellationToken);
        await _recipeRepository.SaveChangesAsync(cancellationToken);

        return ToResponse(recipe);
    }

    public async Task<RecipeListResponse> GetAllAsync(Guid userId, bool includeArchived = false, int skip = 0, int take = 20, CancellationToken cancellationToken = default)
    {
        if (skip < 0)
            throw Error("Количество пропускаемых записей не может быть отрицательным.", "skip");

        if (take < 1 || take > 100)
            throw Error("Размер страницы должен быть от 1 до 100.", "take");

        var result = await _recipeRepository.GetByUserIdAsync(userId, includeArchived, skip, take, cancellationToken);

        var items = result.Items.Select(ToResponse).ToArray();

        return new RecipeListResponse(items, result.TotalCount, skip, take);
    }

    public async Task<RecipeResponse?> GetByIdAsync(Guid id, Guid userId, CancellationToken cancellationToken = default)
    {
        var recipe = await _recipeRepository.GetByIdForUserAsync(id, userId, cancellationToken);

        return recipe is null ? null : ToResponse(recipe);
    }

    public async Task<bool> ArchiveAsync(Guid id, Guid userId, CancellationToken cancellationToken = default)
    {
        var recipe = await _recipeRepository.GetOwnedByIdAsync(id, userId, cancellationToken);

        if (recipe is null)
            return false;

        if (!recipe.IsArchived)
        {
            recipe.IsArchived = true;
            await _recipeRepository.SaveChangesAsync(cancellationToken);
        }

        return true;
    }

    public async Task<RecipeResponse?> UpdateAsync(Guid id, Guid userId, UpdateRecipeRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var error = RecipeValidator.Validate(request).FirstOrDefault();

        if (error is not null)
            throw new ValidationException(error, validatingAttribute: null, value: null);

        var recipe = await _recipeRepository.GetOwnedByIdAsync(id, userId, cancellationToken);

        if (recipe is null)
            return null;

        var remaining = recipe.Ingredients.ToDictionary(ingredient => ingredient.Id);
        var changes = new List<IngredientChange>();
        var added = new List<RecipeIngredient>();
        var ingredients = request.Ingredients!;

        for (var index = 0; index < ingredients.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var ingredient = ingredients[index]!;
            var prefix = $"ingredients[{index}]";

            if (ingredient.Id is not Guid ingredientId)
            {
                var row = await BuildIngredientAsync(
                    recipe.Id, userId, ingredient.FoodProductId,
                    ingredient.WeightGrams, $"{prefix}.foodProductId", cancellationToken);

                added.Add(row);
                continue;
            }

            if (!remaining.Remove(ingredientId, out var existing))
                throw Error("Ингредиент не найден в этом рецепте.", $"{prefix}.id");

            if (existing.FoodProductId != ingredient.FoodProductId)
                throw Error("Нельзя изменить продукт существующего инградиента в рецепте.", $"{prefix}.foodProductId");

            changes.Add(new IngredientChange(existing, ingredient.WeightGrams));
        }

        cancellationToken.ThrowIfCancellationRequested();

        recipe.Name = request.Name!.Trim();
        recipe.FinishedWeightGrams = request.FinishedWeightGrams;

        foreach (var change in changes)
            change.Ingredient.WeightGrams = change.WeightGrams;

        foreach (var removed in remaining.Values)
            recipe.Ingredients.Remove(removed);

        foreach (var ingredient in added)
        {
            recipe.Ingredients.Add(ingredient);
            _recipeRepository.AddIngredient(ingredient);
        }

        await _recipeRepository.SaveChangesAsync(cancellationToken);

        return ToResponse(recipe);
    }

    private async Task<RecipeIngredient> BuildIngredientAsync(Guid recipeId, Guid userId, Guid foodProductId, decimal weightGrams, string field, CancellationToken cancellationToken)
    {
        var product = await _foodProductRepository.GetAvailableByIdAsync(foodProductId, userId, cancellationToken);

        if (product is null || product.IsArchived)
            throw Error("Продукт недоступен для добавления.", field);

        return new RecipeIngredient
        {
            Id = Guid.NewGuid(),
            RecipeId = recipeId,
            FoodProductId = product.Id,
            WeightGrams = weightGrams,
            ProductNameSnapshot = product.Name,
            CarbsPer100GramsSnapshot = product.CarbsPer100Grams
        };
    }

    private static RecipeResponse ToResponse(Recipe recipe)
    {
        var ingredients = recipe.Ingredients.OrderBy(ingredient => ingredient.Id)
                                            .Select(ingredient => new RecipeIngredientResponse(
                                                ingredient.Id,
                                                ingredient.FoodProductId,
                                                ingredient.WeightGrams,
                                                ingredient.ProductNameSnapshot,
                                                ingredient.CarbsPer100GramsSnapshot))
                                            .ToArray();

        return new RecipeResponse(recipe.Id, recipe.Name, recipe.FinishedWeightGrams, recipe.IsArchived, ingredients);
    }

    private static ValidationException Error(string message, string field)
    {
        return new ValidationException(
            new ValidationResult(message, new[] { field }),
            validatingAttribute: null,
            value: null);
    }
}