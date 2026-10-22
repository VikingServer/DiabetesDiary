using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace DiabetesDiary.Errors;

public sealed class ValidationExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not ValidationException validationException)
            return false;

        var message = validationException.ValidationResult.ErrorMessage ?? validationException.Message;

        var errors = validationException.ValidationResult.MemberNames
            .DefaultIfEmpty(string.Empty)
            .Distinct()
            .ToDictionary(field => field, _ => new[] { message });

        var problem = new ValidationProblemDetails(errors)
        {
            Title = "Ошибка проверки данных.",
            Status = StatusCodes.Status400BadRequest
        };

        httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;

        await httpContext.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", cancellationToken: cancellationToken);

        return true;
    }
}