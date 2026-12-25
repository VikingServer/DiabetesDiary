using Microsoft.AspNetCore.Mvc.Filters;
using System.Security.Claims;
using DiabetesDiary.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DiabetesDiary.Controllers;

[ApiController]
[Authorize]
[Route("api/recipes/{id:guid}/photo")]
public sealed class RecipePhotosController(IRecipePhotoService service) : ControllerBase
{
    private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpPut]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(PhotoRequestLimitAttribute.MaxRequestBytes)]
    [PhotoRequestLimit]
    public async Task<IActionResult> Put(Guid id, IFormFile photo, CancellationToken cancellationToken)
    {
        if (photo.Length > RecipePhotoService.MaxBytes)
            return StatusCode(StatusCodes.Status413PayloadTooLarge);

        if (photo.Length == 0)
            return BadRequest("Выберите фотографию.");

        var content = new byte[checked((int)photo.Length)];

        await using var input = photo.OpenReadStream();
        await input.ReadExactlyAsync(content, cancellationToken);

        var saved = await service.SaveAsync(id, UserId, content, cancellationToken);

        return saved ? NoContent() : NotFound();
    }

    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var photo = await service.GetAsync(id, UserId, cancellationToken);

        if (photo is null)
            return NotFound();

        Response.Headers["X-Content-Type-Options"] = "nosniff";

        return File(photo.Content, photo.ContentType);
    }
}
[AttributeUsage(AttributeTargets.Method)]
internal sealed class PhotoRequestLimitAttribute : Attribute, IAsyncResourceFilter
{
    public const int MaxRequestBytes = RecipePhotoService.MaxBytes + 65536;

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var request = context.HttpContext.Request;
        if (request.ContentLength > MaxRequestBytes)
        {
            context.Result = new StatusCodeResult(StatusCodes.Status413PayloadTooLarge);
            return;
        }

        // Read once before MVC converts Kestrel's size exception into a generic model binding error.
        // The form is cached for the IFormFile binder.
        if (request.ContentLength is null && request.HasFormContentType)
        {
            try
            {
                await request.ReadFormAsync(context.HttpContext.RequestAborted);
            }
            catch (Microsoft.AspNetCore.Http.BadHttpRequestException error)
            {
                context.Result = new StatusCodeResult(error.StatusCode);
                return;
            }
            catch (Exception error) when (error is InvalidDataException or IOException)
            {
                context.Result = new BadRequestResult();
                return;
            }
        }

        await next();
    }
}
