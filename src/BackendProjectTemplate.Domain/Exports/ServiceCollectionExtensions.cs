using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BackendProjectTemplate.Domain.Exports;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddExportServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var section = configuration.GetRequiredSection(ExportOptions.SectionName);
        var configuredOptions = section.Get<ExportOptions>()
            ?? throw new InvalidOperationException($"Configuration section '{ExportOptions.SectionName}' is required.");
        configuredOptions.Validate();

        services.AddOptions<ExportOptions>()
            .Bind(section)
            .Validate(options => IsValid(options), "Export configuration is outside its supported bounds.")
            .ValidateOnStart();
        return services;
    }

    public static IServiceCollection AddExportAuthorizationServices(this IServiceCollection services)
    {
        services.AddScoped<ExportRequesterValidator>();
        return services;
    }

    private static bool IsValid(ExportOptions options)
    {
        try
        {
            options.Validate();
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
