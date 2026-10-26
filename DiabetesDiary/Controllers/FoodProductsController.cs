using System.Security.Claims;
using DiabetesDiary.Dtos.FoodProducts;
using DiabetesDiary.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DiabetesDiary.Controllers;

[ApiController]
[Route("api/food-products")]
[Authorize]
public class FoodProductsController : ControllerBase
{
    private readonly IFoodProductService _service;

    public FoodProductsController(IFoodProductService service)
    {
        _service = service;
    }

    private Guid CurrentUserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    public async Task<ActionResult<FoodProductListResponse>> GetAll(
        [FromQuery] string? search = null,
        [FromQuery] bool includeArchived = false,
        [FromQuery] int skip = 0,
        [FromQuery] int take = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await _service.GetAllAsync(CurrentUserId, search, includeArchived, skip, take, cancellationToken);

        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<FoodProductResponse>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await _service.GetByIdAsync(id, CurrentUserId, cancellationToken);

        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost]
    public async Task<ActionResult<FoodProductResponse>> Create(CreateFoodProductRequest request, CancellationToken cancellationToken)
    {
        var result = await _service.CreateAsync(CurrentUserId, request, cancellationToken);

        return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<FoodProductResponse>> Update(Guid id, UpdateFoodProductRequest request, CancellationToken cancellationToken)
    {
        var result = await _service.UpdateAsync(id, CurrentUserId, request, cancellationToken);

        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost("{id:guid}/archive")]
    public async Task<IActionResult> Archive(Guid id, CancellationToken cancellationToken)
    {
        var archived = await _service.ArchiveAsync(id, CurrentUserId, cancellationToken);

        return archived ? NoContent() : NotFound();
    }
}