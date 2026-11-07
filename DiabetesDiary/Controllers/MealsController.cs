using System.Security.Claims;
using DiabetesDiary.Dtos.Meals;
using DiabetesDiary.Serialization;
using DiabetesDiary.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DiabetesDiary.Controllers;

[ApiController]
[Route("api/meals")]
[Authorize]
public class MealsController : ControllerBase
{
    private readonly IMealService _service;

    public MealsController(IMealService service)
    {
        _service = service;
    }

    private Guid CurrentUserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    public async Task<ActionResult<MealListResponse>> GetAll(
        [FromQuery, ModelBinder(BinderType = typeof(UtcMinuteDateTimeModelBinder))]
        DateTime? from = null,

        [FromQuery, ModelBinder(BinderType = typeof(UtcMinuteDateTimeModelBinder))]
        DateTime? to = null,

        [FromQuery] int skip = 0,
        [FromQuery] int take = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await _service.GetAllAsync(CurrentUserId, from, to, skip, take, cancellationToken);

        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<MealResponse>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await _service.GetByIdAsync(id, CurrentUserId, cancellationToken);

        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost]
    public async Task<ActionResult<MealResponse>> Create(CreateMealRequest request, CancellationToken cancellationToken)
    {
        var result = await _service.CreateAsync(CurrentUserId, request, cancellationToken);

        return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var deleted = await _service.DeleteAsync(id, CurrentUserId, cancellationToken);

        return deleted ? NoContent() : NotFound();
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<MealResponse>> Update(Guid id, UpdateMealRequest request, CancellationToken cancellationToken)
    {
        var result = await _service.UpdateAsync(id, CurrentUserId, request, cancellationToken);

        return result is null ? NotFound() : Ok(result);
    }
}