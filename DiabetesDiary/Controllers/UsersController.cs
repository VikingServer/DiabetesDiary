using System.Security.Claims;
using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Dtos.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace DiabetesDiary.Controllers;

[ApiController]
[Route("api/users")]
[Authorize]
public class UsersController : ControllerBase
{
    private readonly UserManager<ApplicationUser> _userManager;

    public UsersController(UserManager<ApplicationUser> userManager)
    {
        _userManager = userManager;
    }

    [HttpGet("me")]
    public async Task<ActionResult<UserProfileResponse>> GetProfile()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var user = await _userManager.FindByIdAsync(userId!);

        if (user is null)
            return NotFound();

        return Ok(new UserProfileResponse(user.Id, user.Email!, user.TargetMin, user.TargetMax));
    }

    [HttpPut("me/target-range")]
    public async Task<ActionResult<UserProfileResponse>> UpdateTargetRange(UpdateTargetRangeRequest request)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var user = await _userManager.FindByIdAsync(userId!);

        if (user is null)
            return NotFound();

        user.TargetMin = request.TargetMin;
        user.TargetMax = request.TargetMax;

        var result = await _userManager.UpdateAsync(user);

        if (!result.Succeeded)
        {
            return Problem(
                statusCode: StatusCodes.Status500InternalServerError,
                title: "Не удалось сохранить целевой диапазон.",
                detail: "Повторите попытку позже.");
        }

        return Ok(new UserProfileResponse(user.Id, user.Email!, user.TargetMin, user.TargetMax));
    }
}