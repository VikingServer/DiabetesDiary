using System.ComponentModel.DataAnnotations;
using System.Globalization;
using DiabetesDiary.Dtos.FoodProducts;
using DiabetesDiary.Validation;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class FoodProductValidatorTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t")]
    [InlineData("\r\n")]
    public void BlankName_IsRejected(string? name)
    {
        var errors = FoodProductValidator.Validate(name, 10m, null).ToList();

        var error = Assert.Single(errors);
        Assert.Contains("name", error.MemberNames);
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData("100", true)]
    [InlineData("12.34", true)]
    [InlineData("12.345", false)]
    [InlineData("12.34000", true)]
    [InlineData("-0.0001", false)]
    [InlineData("100.0001", false)]
    [InlineData("12.34567", false)]
    public void CarbsRangeAndPrecision_AreValidated(string input, bool expectedValid)
    {
        var carbs = decimal.Parse(input, CultureInfo.InvariantCulture);

        var errors = FoodProductValidator.Validate("Тестовый продукт", carbs, null).ToList();

        if (expectedValid)
        {
            Assert.Empty(errors);
        }
        else
        {
            var error = Assert.Single(errors);
            Assert.Contains("carbsPer100Grams", error.MemberNames);
        }
    }

    [Theory]
    [InlineData(200, 500, null)]
    [InlineData(201, 500, "name")]
    [InlineData(200, 501, "source")]
    public void TextLengthLimits_AreValidated(int nameLength, int sourceLength, string? expectedErrorField)
    {
        var name = new string('А', nameLength);
        var source = new string('Б', sourceLength);

        var errors = FoodProductValidator.Validate(name, 10m, source).ToList();

        if (expectedErrorField is null)
        {
            Assert.Empty(errors);
        }
        else
        {
            var error = Assert.Single(errors);
            Assert.Contains(expectedErrorField, error.MemberNames);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Requests_RejectInvalidCarbs(bool create)
    {
        IValidatableObject request = create
            ? new CreateFoodProductRequest("Тестовый продукт", 101m)
            : new UpdateFoodProductRequest("Тестовый продукт", 101m);

        var errors = request.Validate(new ValidationContext(request)).ToList();

        var error = Assert.Single(errors);
        Assert.Contains("carbsPer100Grams", error.MemberNames);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Requests_AcceptValidData(bool create)
    {
        IValidatableObject request = create
            ? new CreateFoodProductRequest("Тестовый продукт", 12.34m)
            : new UpdateFoodProductRequest("Тестовый продукт", 12.34m);

        var errors = request.Validate(new ValidationContext(request)).ToList();

        Assert.Empty(errors);
    }
}
