using System.ComponentModel.DataAnnotations;
using System.Globalization;
using DiabetesDiary.Services;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class MealCalculatorV1Tests
{
    [Theory]
    [InlineData("125.50", "12.34", "15.49")]
    [InlineData("100", "12.34", "12.34")]
    [InlineData("0.01", "100", "0.01")]
    [InlineData("5000", "0", "0")]
    [InlineData("5000", "20", "1000")]
    [InlineData("1000", "100", "1000")]
    [InlineData("0.50", "1", "0.01")]
    [InlineData("0.10", "4.99", "0")]
    [InlineData("0.10", "5.01", "0.01")]
    [InlineData("12.34000", "10.000", "1.23")]
    public void ProductCarbs_UsesDecimalAndRoundsFinalResult(string weight, string nutrition, string expected)
    {
        var result = MealCalculatorV1.CalculateProductCarbs(Parse(weight), Parse(nutrition));

        Assert.Equal(Parse(expected), result);
    }

    [Theory]
    [InlineData("0", "10", "weightGrams")]
    [InlineData("-0.01", "10", "weightGrams")]
    [InlineData("5000.01", "10", "weightGrams")]
    [InlineData("0.001", "10", "weightGrams")]
    [InlineData("12.345", "10", "weightGrams")]
    [InlineData("79228162514264337593543950335", "10", "weightGrams")]
    [InlineData("100", "-0.01", "carbsPer100Grams")]
    [InlineData("100", "100.01", "carbsPer100Grams")]
    [InlineData("100", "12.345", "carbsPer100Grams")]
    [InlineData("100", "79228162514264337593543950335", "carbsPer100Grams")]
    [InlineData("2000", "60", "carbsGrams")]
    // Не допускаем превышение максимума, даже если округление скрыло бы его.
    [InlineData("3333.34", "30", "carbsGrams")]
    public void ProductCarbs_RejectsInvalidInputWithFieldError(string weight, string nutrition, string field)
    {
        var exception = Assert.Throws<ValidationException>(() =>
            MealCalculatorV1.CalculateProductCarbs(Parse(weight), Parse(nutrition)));

        Assert.Equal(field, Assert.Single(exception.ValidationResult.MemberNames));
        Assert.False(string.IsNullOrWhiteSpace(exception.ValidationResult.ErrorMessage));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("0.01")]
    [InlineData("12.34")]
    [InlineData("1000")]
    [InlineData("12.34000")]
    public void ManualCarbs_PreservesValidInput(string input)
    {
        var value = Parse(input);

        Assert.Equal(value, MealCalculatorV1.ValidateManualCarbs(value));
    }

    [Theory]
    [InlineData("-0.01")]
    [InlineData("1000.01")]
    [InlineData("0.001")]
    [InlineData("12.345")]
    [InlineData("79228162514264337593543950335")]
    public void ManualCarbs_RejectsInvalidInputWithoutRounding(string input)
    {
        var exception = Assert.Throws<ValidationException>(() => MealCalculatorV1.ValidateManualCarbs(Parse(input)));

        Assert.Equal("carbsGrams", Assert.Single(exception.ValidationResult.MemberNames));
        Assert.False(string.IsNullOrWhiteSpace(exception.ValidationResult.ErrorMessage));
    }

    [Theory]
    [InlineData("0", "0")]
    [InlineData("15.23;3.21;0", "18.44")]
    [InlineData("0.10;0.20", "0.30")]
    [InlineData("999.99;0.01", "1000")]
    public void MealCarbs_SumsSavedValuesExactly(string values, string expected)
    {
        var items = values.Split(';').Select(Parse).ToArray();

        Assert.Equal(Parse(expected), MealCalculatorV1.CalculateMealCarbs(items));
    }

    [Fact]
    public void MealCarbs_AllowsOneHundredItemsAtTotalLimit()
    {
        var items = Enumerable.Repeat(10m, 100).ToArray();

        Assert.Equal(1000m, MealCalculatorV1.CalculateMealCarbs(items));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void MealCarbs_RejectsInvalidItemCount(int count)
    {
        AssertFieldError(() => MealCalculatorV1.CalculateMealCarbs(new decimal[count]), "items");
    }

    [Fact]
    public void MealCarbs_RejectsNullCollection()
    {
        var exception = Assert.Throws<ArgumentNullException>(() =>
            MealCalculatorV1.CalculateMealCarbs(null!));

        Assert.Equal("itemCarbs", exception.ParamName);
    }

    [Theory]
    [InlineData("-0.01")]
    [InlineData("1000.01")]
    [InlineData("0.001")]
    [InlineData("79228162514264337593543950335")]
    public void MealCarbs_RejectsInvalidItemBeforeAddingIt(string invalidValue)
    {
        AssertFieldError(() => MealCalculatorV1.CalculateMealCarbs(
            new[] { 1m, Parse(invalidValue) }), "items");
    }

    [Fact]
    public void MealCarbs_RejectsExcessTotalOfIndividuallyValidItems()
    {
        AssertFieldError(() => MealCalculatorV1.CalculateMealCarbs(
            new[] { 1000m, 0.01m }), "items");
    }

    [Fact]
    public void MealCarbs_AddsRoundedLinesRatherThanRoundingTheirCombinedRawResult()
    {
        // Каждая строка содержит 0,005 г до округления и сохраняется как 0,01 г.
        var first = MealCalculatorV1.CalculateProductCarbs(0.50m, 1m);
        var second = MealCalculatorV1.CalculateProductCarbs(0.50m, 1m);
        var manual = MealCalculatorV1.ValidateManualCarbs(0.10m);

        Assert.Equal(0.12m, MealCalculatorV1.CalculateMealCarbs(new[] { first, second, manual }));
    }

    [Theory]
    [InlineData("0", "0")]
    [InlineData("12", "1")]
    [InlineData("18.44", "1.54")]
    [InlineData("1000", "83.33")]
    [InlineData("0.05", "0")]
    [InlineData("0.06", "0.01")]
    [InlineData("0.07", "0.01")]
    public void BreadUnits_DividesByCoefficientAndRoundsToTwoPlaces(string carbs, string expected)
    {
        Assert.Equal(Parse(expected), MealCalculatorV1.CalculateBreadUnits(Parse(carbs), 12m));
    }

    [Theory]
    [InlineData("-0.01", "12", "carbsGrams")]
    [InlineData("1000.01", "12", "carbsGrams")]
    [InlineData("12.345", "12", "carbsGrams")]
    [InlineData("79228162514264337593543950335", "12", "carbsGrams")]
    [InlineData("12", "0", "carbsGramsPerBreadUnit")]
    [InlineData("12", "-12", "carbsGramsPerBreadUnit")]
    [InlineData("12", "10", "carbsGramsPerBreadUnit")]
    [InlineData("12", "12.001", "carbsGramsPerBreadUnit")]
    public void BreadUnits_RejectsInvalidCarbsOrCoefficient(string carbs, string coefficient, string field)
    {
        AssertFieldError(() => MealCalculatorV1.CalculateBreadUnits(Parse(carbs), Parse(coefficient)), field);
    }

    [Fact]
    public void RecipePortion_UsesAllIngredientsAndCorrectedFinishedWeight()
    {
        var ingredients = new[] { (WeightGrams: 100m, CarbsPer100Grams: 40m), (WeightGrams: 200m, CarbsPer100Grams: 10m) };

        Assert.Equal(15m, MealCalculatorV1.CalculateRecipePortionCarbs(ingredients, 150m, 600m));
        Assert.Equal(18m, MealCalculatorV1.CalculateRecipePortionCarbs(ingredients, 150m, 500m));
        Assert.Equal(60m, MealCalculatorV1.CalculateRecipePortionCarbs(ingredients, 500m, 500m));
    }

    [Theory]
    [InlineData("125.50", "12.34", "50.25", "251", "3.10")]
    [InlineData("0.50", "1", "1", "1", "0.01")]
    [InlineData("0.10", "4.99", "1", "1", "0")]
    [InlineData("0.10", "5.01", "1", "1", "0.01")]
    [InlineData("0.01", "100", "0.01", "0.01", "0.01")]
    [InlineData("100000", "0", "5000", "100000", "0")]
    [InlineData("100000", "20", "5000", "100000", "1000")]
    [InlineData("100.000", "10.000", "100.000", "100.000", "10")]
    public void RecipePortion_UsesDecimalAndRoundsOnlyFinalResult(string ingredientWeight, string nutrition, string portion, string finished, string expected)
    {
        var ingredients = new[] { (Parse(ingredientWeight), Parse(nutrition)) };
        Assert.Equal(Parse(expected), MealCalculatorV1.CalculateRecipePortionCarbs(ingredients, Parse(portion), Parse(finished)));
    }

    [Fact]
    public void RecipePortion_DoesNotRoundEachIngredientBeforeSumming()
    {
        var ingredients = new[] { (0.50m, 1m), (0.50m, 1m) };
        // Каждый ингредиент даёт 0,005 г. Сначала суммируем, затем округляем порцию.
        Assert.Equal(0.01m, MealCalculatorV1.CalculateRecipePortionCarbs(ingredients, 1m, 1m));
    }

    [Theory]
    [InlineData("0", "100", "weightGrams")]
    [InlineData("-0.01", "100", "weightGrams")]
    [InlineData("5000.01", "100000", "weightGrams")]
    [InlineData("0.001", "100", "weightGrams")]
    [InlineData("100", "0", "finishedWeightGrams")]
    [InlineData("100", "-1", "finishedWeightGrams")]
    [InlineData("100", "100000.01", "finishedWeightGrams")]
    [InlineData("100", "100.001", "finishedWeightGrams")]
    [InlineData("100.01", "100", "weightGrams")]
    [InlineData("79228162514264337593543950335", "100", "weightGrams")]
    [InlineData("100", "79228162514264337593543950335", "finishedWeightGrams")]
    public void RecipePortion_RejectsInvalidPortionAndFinishedWeights(string portion, string finished, string field)
    {
        AssertFieldError(() => MealCalculatorV1.CalculateRecipePortionCarbs(new[] { (100m, 10m) }, Parse(portion), Parse(finished)), field);
    }

    [Theory]
    [InlineData("0", "10", "ingredients[1].weightGrams")]
    [InlineData("-1", "10", "ingredients[1].weightGrams")]
    [InlineData("100000.01", "10", "ingredients[1].weightGrams")]
    [InlineData("12.345", "10", "ingredients[1].weightGrams")]
    [InlineData("100", "-0.01", "ingredients[1].carbsPer100Grams")]
    [InlineData("100", "100.01", "ingredients[1].carbsPer100Grams")]
    [InlineData("100", "12.345", "ingredients[1].carbsPer100Grams")]
    [InlineData("79228162514264337593543950335", "10", "ingredients[1].weightGrams")]
    [InlineData("100", "79228162514264337593543950335", "ingredients[1].carbsPer100Grams")]
    public void RecipePortion_RejectsInvalidIngredientWithIndexedField(string weight, string nutrition, string field)
    {
        var ingredients = new[] { (100m, 10m), (Parse(weight), Parse(nutrition)) };
        AssertFieldError(() => MealCalculatorV1.CalculateRecipePortionCarbs(ingredients, 100m, 1000m), field);
    }

    [Fact]
    public void RecipePortion_RejectsExcessCarbsBeforeRounding()
    {
        // 1000,002 округлились бы до 1000,00, но исходный результат уже превышает предел.
        AssertFieldError(() => MealCalculatorV1.CalculateRecipePortionCarbs(new[] { (3333.34m, 30m) }, 1m, 1m), "carbsGrams");
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(200, true)]
    [InlineData(201, false)]
    public void RecipePortion_ValidatesIngredientCount(int count, bool valid)
    {
        var ingredients = Enumerable.Repeat((1m, 1m), count).ToArray();

        if (valid)
            Assert.Equal(2m, MealCalculatorV1.CalculateRecipePortionCarbs(ingredients, 1m, 1m));
        else
            AssertFieldError(() => MealCalculatorV1.CalculateRecipePortionCarbs(ingredients, 1m, 1m), "ingredients");
    }

    [Fact]
    public void RecipePortion_RejectsMissingComposition()
    {
        Assert.Throws<ArgumentNullException>(() => MealCalculatorV1.CalculateRecipePortionCarbs(null!, 100m, 500m));
    }

    private static void AssertFieldError(Action action, string field)
    {
        var exception = Assert.Throws<ValidationException>(action);

        Assert.Equal(field, Assert.Single(exception.ValidationResult.MemberNames));
        Assert.False(string.IsNullOrWhiteSpace(exception.ValidationResult.ErrorMessage));
    }

    private static decimal Parse(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);
}
