using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace ShinyBotHunter.Controllers
{
    public class ControllerExceptionFilter(ILogger<ControllerExceptionFilter> logger) : IExceptionFilter
    {
        public void OnException(ExceptionContext context)
        {
            var request = context.HttpContext.Request;
            if (context.Exception is ArgumentException or InvalidOperationException or FileNotFoundException)
            {
                logger.LogWarning(context.Exception, "{Method} {Path} refused", request.Method, request.Path);
                context.Result = new BadRequestObjectResult(context.Exception.Message);
            }
            else
            {
                logger.LogError(context.Exception, "{Method} {Path} failed", request.Method, request.Path);
                // Not StatusCodeResult: [ApiController] would give that a ProblemDetails body, which the dashboard prints.
                context.Result = new ContentResult { StatusCode = StatusCodes.Status500InternalServerError };
            }
            context.ExceptionHandled = true;
        }
    }
}
