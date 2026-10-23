using System.Security.Claims;
using DiabetesDiary.Controllers;
using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Dtos.Users;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace DiabetesDiary.IntegrationTests;

public sealed class UsersControllerTests
{
    [Fact]
    public async Task UpdateTargetRange_WhenSaveFails_Returns500()
    {
        // Подготовка пользователя.
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "test@example.com",
            TargetMin = 4m,
            TargetMax = 10m
        };

        var userManager = new Mock<UserManager<ApplicationUser>>(
            Mock.Of<IUserStore<ApplicationUser>>(),
            Options.Create(new IdentityOptions()),
            new PasswordHasher<ApplicationUser>(),
            Array.Empty<IUserValidator<ApplicationUser>>(),
            Array.Empty<IPasswordValidator<ApplicationUser>>(),
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            Mock.Of<IServiceProvider>(),
            NullLogger<UserManager<ApplicationUser>>.Instance);

        // Поиск пользователя завершается успешно.
        userManager
            .Setup(manager => manager.FindByIdAsync(user.Id.ToString()))
            .ReturnsAsync(user);

        // Сохранение возвращает ошибку без исключения.
        userManager
            .Setup(manager => manager.UpdateAsync(user))
            .ReturnsAsync(IdentityResult.Failed(new IdentityError
            {
                Code = "TestSaveFailure",
                Description = "Тестовая ошибка сохранения."
            }));

        var controller = new UsersController(userManager.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        new[]
                        {
                            new Claim(
                                ClaimTypes.NameIdentifier,
                                user.Id.ToString())
                        },
                        authenticationType: "Test"))
                }
            }
        };

        // Выполнение.
        var response = await controller.UpdateTargetRange(new UpdateTargetRangeRequest(5m, 9m));

        // Проверка ответа.
        var result = Assert.IsType<ObjectResult>(response.Result);
        Assert.Equal(StatusCodes.Status500InternalServerError, result.StatusCode);

        var problem = Assert.IsType<ProblemDetails>(result.Value);
        Assert.Equal(StatusCodes.Status500InternalServerError, problem.Status);
        Assert.Equal("Не удалось сохранить целевой диапазон.", problem.Title);
        Assert.Equal("Повторите попытку позже.", problem.Detail);

        // Проверяем, что контроллер действительно пытался
        // сохранить новые границы.
        userManager.Verify(manager => manager.UpdateAsync(
            It.Is<ApplicationUser>(updated =>
                updated.Id == user.Id &&
                updated.TargetMin == 5m &&
                updated.TargetMax == 9m)),
            Times.Once);
    }
}