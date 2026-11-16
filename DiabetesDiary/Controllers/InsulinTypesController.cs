using DiabetesDiary.Dtos.InsulinDoses;
using DiabetesDiary.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using DiabetesDiary.Domain.Enums;

namespace DiabetesDiary.Controllers;

[ApiController]
[Route("api/insulin-types")]
[Authorize]
public class InsulinTypesController(IInsulinDoseService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IEnumerable<InsulinTypeResponse>>> GetAll([FromQuery] InsulinKind? kind = null)
    {
        var result = await service.GetTypesAsync(kind);

        return Ok(result);
    }
}
