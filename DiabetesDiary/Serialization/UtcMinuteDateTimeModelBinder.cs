using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace DiabetesDiary.Serialization;

public sealed class UtcMinuteDateTimeModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        var result = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
        
        if (result == ValueProviderResult.None)
            return Task.CompletedTask;

        bindingContext.ModelState.SetModelValue(bindingContext.ModelName, result);
        
        if (UtcMinuteDateTimeConverter.TryParse(result.FirstValue, out var value))
            bindingContext.Result = ModelBindingResult.Success(value);
        else
            bindingContext.ModelState.TryAddModelError(bindingContext.ModelName, UtcMinuteDateTimeConverter.ErrorMessage);

        return Task.CompletedTask;
    }
}
