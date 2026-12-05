using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the single API problem pipeline: <see cref="IProblemDetailsService"/> customization (exception
    /// handler, middleware, rate limiter, MVC <c>Problem()</c>, client-error mapping and automatic model-state
    /// validation), the MVC result filter for directly serialized problem objects, problem bodies for
    /// authorization challenges and forbids, and the global exception handler.
    /// </summary>
    public static IServiceCollection AddApiProblemDetails(this IServiceCollection services)
    {
        services.AddSingleton<ApiProblemDetailsEnricher>();
        services.AddProblemDetails(options =>
        {
            options.CustomizeProblemDetails = context =>
                context.HttpContext.RequestServices
                    .GetRequiredService<ApiProblemDetailsEnricher>()
                    .Customize(context);
        });
        services.AddSingleton<ProblemDetailsResultFilter>();
        services.Configure<MvcOptions>(options => options.Filters.AddService<ProblemDetailsResultFilter>());
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProblemDetailsAuthorizationResultHandler>();
        services.AddExceptionHandler<GlobalExceptionHandler>();

        return services;
    }
}
