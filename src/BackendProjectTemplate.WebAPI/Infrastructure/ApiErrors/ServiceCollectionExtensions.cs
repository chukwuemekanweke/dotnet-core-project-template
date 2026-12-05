using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the framework error boundaries that build their responses with <see cref="ApiProblem"/>:
    /// automatic model validation, authorization challenge/forbid and the global exception handler.
    /// MVC client-error mapping is switched off so the framework never generates its own problem bodies; empty
    /// error responses are completed by <see cref="ApplicationBuilderExtensions.UseApiStatusCodePages"/>.
    /// </summary>
    public static IServiceCollection AddApiProblemDetails(this IServiceCollection services)
    {
        services.Configure<ApiBehaviorOptions>(options =>
        {
            options.SuppressMapClientErrors = true;
            options.InvalidModelStateResponseFactory = context =>
                ApiProblem.Validation(context.HttpContext, new ValidationProblemDetails(context.ModelState).Errors);
        });

        // UseExceptionHandler() requires IProblemDetailsService to be registered; GlobalExceptionHandler writes the body.
        services.AddProblemDetails();
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProblemDetailsAuthorizationResultHandler>();

        return services;
    }
}
