using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Interfaces;
using DiabetesDiary.Dtos.FoodProducts;
using DiabetesDiary.Services;
using Moq;
using Xunit;
using System.ComponentModel.DataAnnotations;

namespace DiabetesDiary.IntegrationTests;

public sealed class FoodProductServiceTests
{
    [Fact]
    public async Task Create_AssignsOwnerAndSavesProduct()
    {
        var userId = Guid.NewGuid();
        var ct = TestContext.Current.CancellationToken;
        var repository = new Mock<IFoodProductRepository>(MockBehavior.Strict);

        repository.Setup(r => r.AddAsync(It.IsAny<FoodProduct>(), ct)).Returns(Task.CompletedTask);

        repository.Setup(r => r.SaveChangesAsync(ct)).ReturnsAsync(1);

        var service = new FoodProductService(repository.Object);
        var request = new CreateFoodProductRequest("  Тестовый продукт  ", 12.3456m, "  Тестовый источник  ");

        var result = await service.CreateAsync(userId, request, ct);

        Assert.NotEqual(Guid.Empty, result.Id);
        Assert.Equal((Guid?)userId, result.OwnerId);
        Assert.Equal("Тестовый продукт", result.Name);
        Assert.Equal(12.3456m, result.CarbsPer100Grams);
        Assert.Equal("Тестовый источник", result.Source);
        Assert.False(result.IsArchived);

        repository.Verify(r => r.AddAsync(
            It.Is<FoodProduct>(p =>
                p.Id == result.Id &&
                p.OwnerId == userId &&
                p.Name == result.Name &&
                p.CarbsPer100Grams == result.CarbsPer100Grams &&
                p.Source == result.Source &&
                !p.IsArchived),
            ct), Times.Once);

        repository.Verify(r => r.SaveChangesAsync(ct), Times.Once);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task UpdateAndArchive_WhenOwnedProductNotFound_DoNotSave()
    {
        var userId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var ct = TestContext.Current.CancellationToken;
        var repository = new Mock<IFoodProductRepository>(MockBehavior.Strict);

        repository.Setup(r => r.GetOwnedByIdAsync(productId, userId, ct)).ReturnsAsync((FoodProduct?)null);

        var service = new FoodProductService(repository.Object);
        var request = new UpdateFoodProductRequest("Тестовый продукт", 10m);

        var updated = await service.UpdateAsync(productId, userId, request, ct);
        var archived = await service.ArchiveAsync(productId, userId, ct);

        Assert.Null(updated);
        Assert.False(archived);

        repository.Verify(r => r.GetOwnedByIdAsync(productId, userId, ct), Times.Exactly(2));

        repository.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Archive_IsSuccessfulForActiveAndArchivedProduct(bool alreadyArchived)
    {
        var userId = Guid.NewGuid();
        var ct = TestContext.Current.CancellationToken;
        var product = new FoodProduct
        {
            Id = Guid.NewGuid(),
            Name = "Тестовый продукт",
            CarbsPer100Grams = 10m,
            OwnerId = userId,
            IsArchived = alreadyArchived
        };

        var repository = new Mock<IFoodProductRepository>(MockBehavior.Strict);

        repository.Setup(r => r.GetOwnedByIdAsync(product.Id, userId, ct)).ReturnsAsync(product);

        if (!alreadyArchived)
            repository.Setup(r => r.SaveChangesAsync(ct)).ReturnsAsync(1);

        var service = new FoodProductService(repository.Object);

        var result = await service.ArchiveAsync(product.Id, userId, ct);

        Assert.True(result);
        Assert.True(product.IsArchived);
        Assert.Equal((Guid?)userId, product.OwnerId);

        repository.Verify(r => r.GetOwnedByIdAsync(product.Id, userId, ct), Times.Once);

        repository.Verify(r => r.SaveChangesAsync(ct), alreadyArchived ? Times.Never() : Times.Once());

        repository.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Update_ChangesFieldsAndPreservesOwnershipAndArchive(bool archived)
    {
        var userId = Guid.NewGuid();
        var ct = TestContext.Current.CancellationToken;
        var product = new FoodProduct
        {
            Id = Guid.NewGuid(),
            Name = "Старое название",
            CarbsPer100Grams = 10m,
            OwnerId = userId,
            Source = "Старый источник",
            IsArchived = archived
        };

        var repository = new Mock<IFoodProductRepository>(MockBehavior.Strict);

        repository.Setup(r => r.GetOwnedByIdAsync(product.Id, userId, ct)).ReturnsAsync(product);
        repository.Setup(r => r.SaveChangesAsync(ct)).ReturnsAsync(1);

        var service = new FoodProductService(repository.Object);
        var request = new UpdateFoodProductRequest("  Новое название  ", 25.4321m);

        var result = await service.UpdateAsync(product.Id, userId, request, ct);

        Assert.NotNull(result);
        Assert.Equal(product.Id, result.Id);
        Assert.Equal("Новое название", result.Name);
        Assert.Equal(25.4321m, result.CarbsPer100Grams);
        Assert.Null(result.Source);
        Assert.Equal((Guid?)userId, result.OwnerId);
        Assert.Equal(archived, result.IsArchived);

        Assert.Equal(result.Name, product.Name);
        Assert.Equal(result.CarbsPer100Grams, product.CarbsPer100Grams);
        Assert.Null(product.Source);
        Assert.Equal((Guid?)userId, product.OwnerId);
        Assert.Equal(archived, product.IsArchived);

        repository.Verify(r => r.GetOwnedByIdAsync(product.Id, userId, ct), Times.Once);
        repository.Verify(r => r.SaveChangesAsync(ct), Times.Once);
        repository.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InvalidProductData_IsRejectedWithoutSaving(bool create)
    {
        var userId = Guid.NewGuid();
        var ct = TestContext.Current.CancellationToken;
        var product = new FoodProduct
        {
            Id = Guid.NewGuid(),
            Name = "Старое название",
            CarbsPer100Grams = 10m,
            OwnerId = userId,
            Source = "Старый источник"
        };

        var repository = new Mock<IFoodProductRepository>(MockBehavior.Strict);

        if (!create)
            repository.Setup(r => r.GetOwnedByIdAsync(product.Id, userId, ct)).ReturnsAsync(product);

        var service = new FoodProductService(repository.Object);

        var exception = await Assert.ThrowsAsync<ValidationException>(async () =>
        {
            if (create)
                await service.CreateAsync(userId, new CreateFoodProductRequest("Новое название", 101m), ct);
            else
                await service.UpdateAsync(product.Id, userId, new UpdateFoodProductRequest("Новое название", 101m), ct);
        });

        Assert.Contains("carbsPer100Grams", exception.ValidationResult.MemberNames);
        Assert.Equal("Старое название", product.Name);
        Assert.Equal(10m, product.CarbsPer100Grams);
        Assert.Equal("Старый источник", product.Source);

        if (!create)
            repository.Verify(r => r.GetOwnedByIdAsync(product.Id, userId, ct), Times.Once);

        repository.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(-1, 20, "skip")]
    [InlineData(0, 0, "take")]
    [InlineData(0, 101, "take")]
    public async Task InvalidPagination_IsRejected(int skip, int take, string expectedField)
    {
        var repository = new Mock<IFoodProductRepository>(MockBehavior.Strict);
        var service = new FoodProductService(repository.Object);
        var ct = TestContext.Current.CancellationToken;

        var exception = await Assert.ThrowsAsync<ValidationException>(async () =>
        {
            await service.GetAllAsync(Guid.NewGuid(), skip: skip, take: take, cancellationToken: ct);
        });

        Assert.Contains(expectedField, exception.ValidationResult.MemberNames);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GetAll_ReturnsMappedItemsAndPagination()
    {
        var userId = Guid.NewGuid();
        var ct = TestContext.Current.CancellationToken;
        var product = new FoodProduct
        {
            Id = Guid.NewGuid(),
            Name = "Тестовый продукт",
            CarbsPer100Grams = 12.3456m,
            OwnerId = userId,
            Source = "Тестовый источник",
            IsArchived = true
        };

        IReadOnlyList<FoodProduct> products = new[] { product };

        var repository = new Mock<IFoodProductRepository>(MockBehavior.Strict);

        repository.Setup(r => r.GetAvailableAsync(userId, "продукт", true, 5, 20, ct)).ReturnsAsync((Items: products, TotalCount: 37));

        var service = new FoodProductService(repository.Object);

        var result = await service.GetAllAsync(userId, "продукт", true, 5, 20, ct);

        Assert.Equal(37, result.TotalCount);
        Assert.Equal(5, result.Skip);
        Assert.Equal(20, result.Take);

        var expected = new FoodProductResponse(
            product.Id, product.Name, product.CarbsPer100Grams,
            product.OwnerId, product.Source, product.IsArchived);

        Assert.Equal(expected, Assert.Single(result.Items));

        repository.Verify(r => r.GetAvailableAsync(userId, "продукт", true, 5, 20, ct), Times.Once);

        repository.VerifyNoOtherCalls();
    }
}