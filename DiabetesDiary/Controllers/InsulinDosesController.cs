using System.Security.Claims;
using DiabetesDiary.Dtos.InsulinDoses;
using DiabetesDiary.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using DiabetesDiary.Serialization;

namespace DiabetesDiary.Controllers;

[ApiController]
[Route("api/insulin-doses")]
[Authorize]
public class InsulinDosesController : ControllerBase
{
    private readonly IInsulinDoseService _service;

    public InsulinDosesController(IInsulinDoseService service)
    {
        _service = service;
    }

    private Guid CurrentUserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    public async Task<ActionResult<IEnumerable<InsulinDoseResponse>>> GetAll(
        [FromQuery, ModelBinder(BinderType = typeof(UtcMinuteDateTimeModelBinder))] DateTime? from,
        [FromQuery, ModelBinder(BinderType = typeof(UtcMinuteDateTimeModelBinder))] DateTime? to)
    {
        var result = await _service.GetAllAsync(CurrentUserId, from, to);

        return Ok(result);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<InsulinDoseResponse>> GetById(Guid id)
    {
        var result = await _service.GetByIdAsync(id, CurrentUserId);

        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost]
    public async Task<ActionResult<InsulinDoseResponse>> Create(CreateInsulinDoseRequest request)
    {
        var result = await _service.CreateAsync(CurrentUserId, request);

        return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
    }

    [HttpPut("{id}")]
    public async Task<ActionResult<InsulinDoseResponse>> Update(Guid id, UpdateInsulinDoseRequest request)
    {
        var result = await _service.UpdateAsync(id, CurrentUserId, request);

        return result is null ? NotFound() : Ok(result);
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var deleted = await _service.DeleteAsync(id, CurrentUserId);

        return deleted ? NoContent() : NotFound();
    }
}
