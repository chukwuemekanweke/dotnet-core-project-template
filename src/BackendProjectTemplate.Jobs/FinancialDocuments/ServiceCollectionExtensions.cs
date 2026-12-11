using BackendProjectTemplate.Application.FinancialDocuments;
using BackendProjectTemplate.Jobs.Infrastructure.BackgroundServices;

namespace BackendProjectTemplate.Jobs.FinancialDocuments;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddFinancialDocumentReconciliation(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<FinancialDocumentIssuanceOptions>(configuration.GetSection(FinancialDocumentIssuanceOptions.SectionName));
        services.Configure<FinancialDocumentReconciliationOptions>(configuration.GetSection(FinancialDocumentReconciliationOptions.SectionName));
        services.AddSingleton(new BackgroundServiceDescriptor(FinancialDocumentReconciliationProcessor.ServiceName));
        services.AddHostedService<FinancialDocumentReconciliationProcessor>();

        return services;
    }
}
