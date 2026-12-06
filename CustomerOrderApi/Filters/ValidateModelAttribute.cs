using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CustomerOrderApi.Filters;

/// <summary>
/// Глобальный фильтр проверки ModelState (ЛР № 9).
/// Позволяет не дублировать проверку ModelState.IsValid в каждом действии:
/// при невалидной модели запрос сразу отклоняется с кодом 400 и ProblemDetails.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class ValidateModelAttribute : ActionFilterAttribute
{
    /// <inheritdoc />
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        if (!context.ModelState.IsValid)
        {
            // ValidationProblemDetails формируется на основе ModelState.
            var problem = new ValidationProblemDetails(context.ModelState)
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Некорректные входные данные",
                Type = "https://tools.ietf.org/html/rfc7231#section-6.5.1",
                Instance = context.HttpContext.Request.Path
            };

            context.Result = new BadRequestObjectResult(problem);
        }
    }
}
