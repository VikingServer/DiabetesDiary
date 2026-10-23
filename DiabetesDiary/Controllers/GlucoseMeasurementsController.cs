using System.Security.Claims;
using DiabetesDiary.Dtos.GlucoseMeasurements;
using DiabetesDiary.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using DiabetesDiary.Serialization;

namespace DiabetesDiary.Controllers;

[ApiController]
[Route("api/glucose-measurements")]
[Authorize]
public class GlucoseMeasurementsController : ControllerBase
{
    private readonly IGlucoseMeasurementService _service;

    public GlucoseMeasurementsController(IGlucoseMeasurementService service)
    {
        _service = service;
    }

    private Guid CurrentUserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    public async Task<ActionResult<IEnumerable<GlucoseMeasurementResponse>>> GetAll(
        [FromQuery, ModelBinder(BinderType = typeof(UtcMinuteDateTimeModelBinder))] DateTime? from,
        [FromQuery, ModelBinder(BinderType = typeof(UtcMinuteDateTimeModelBinder))] DateTime? to)
    {
        var result = await _service.GetAllAsync(CurrentUserId, from, to);
        
        return Ok(result);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<GlucoseMeasurementResponse>> GetById(Guid id)
    {
        var result = await _service.GetByIdAsync(id, CurrentUserId);
        
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost]
    public async Task<ActionResult<GlucoseMeasurementResponse>> Create(CreateGlucoseMeasurementRequest request)
    {
        var result = await _service.CreateAsync(CurrentUserId, request);
        
        return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
    }

    [HttpPut("{id}")]
    public async Task<ActionResult<GlucoseMeasurementResponse>> Update(Guid id, UpdateGlucoseMeasurementRequest request)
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
