using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Jobs.Infrastructure.BackgroundServices;

namespace BackendProjectTemplate.Jobs.Exports;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddExportMaintenance(this IServiceCollection services, IConfiguration configuration)
    {
        var configuredOptions = configuration.GetSection(ExportOptions.SectionName).Get<ExportOptions>() ?? new ExportOptions();
        configuredOptions.Validate();
        services.Configure<ExportOptions>(configuration.GetSection(ExportOptions.SectionName));
        services.AddSingleton(new BackgroundServiceDescriptor(ExportMaintenanceProcessor.ServiceName));
        services.AddHostedService<ExportMaintenanceProcessor>();
        return services;
    }
}
