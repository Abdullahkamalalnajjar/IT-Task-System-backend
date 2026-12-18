using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Extensions.Hosting;
using ItTaskSystem.Api.Extensions;

namespace ItTaskSystem.Api.Infrastructure;

public sealed class GlobalExceptionHandler(IHostEnvironment environment, ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            // The client went away; there is nobody to answer.
            return true;
        }

        logger.LogError(exception, "Unhandled exception for {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);

        await httpContext
            .ToProblem(exception, environment.IsDevelopment())
            .ExecuteAsync(httpContext);

        return true;
    }
}
