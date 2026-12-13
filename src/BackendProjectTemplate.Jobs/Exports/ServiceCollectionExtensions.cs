using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Jobs.Infrastructure.BackgroundServices;

namespace BackendProjectTemplate.Jobs.Exports;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddExportMaintenance(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddExportServices(configuration);
        services.AddSingleton(new BackgroundServiceDescriptor(ExportMaintenanceProcessor.ServiceName));
        services.AddHostedService<ExportMaintenanceProcessor>();
        return services;
    }
}
