using BackendProjectTemplate.Application.FinancialDocuments;
using BackendProjectTemplate.Jobs.Infrastructure.BackgroundServices;

namespace BackendProjectTemplate.Jobs.FinancialDocuments;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddFinancialDocumentReconciliation(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration
            .GetSection(FinancialDocumentReconciliationOptions.SectionName)
            .Get<FinancialDocumentReconciliationOptions>()
            ?? throw new InvalidOperationException(
                $"Configuration section '{FinancialDocumentReconciliationOptions.SectionName}' is required.");
        options.Validate();

        // The reconciliation boundary must match the Consumer's issuance configuration, so both validate it alike.
        var issuanceOptions = configuration.GetSection(FinancialDocumentIssuanceOptions.SectionName).Get<FinancialDocumentIssuanceOptions>()
            ?? new FinancialDocumentIssuanceOptions();
        issuanceOptions.Validate();

        services.Configure<FinancialDocumentIssuanceOptions>(configuration.GetSection(FinancialDocumentIssuanceOptions.SectionName));
        services.Configure<FinancialDocumentReconciliationOptions>(configuration.GetSection(FinancialDocumentReconciliationOptions.SectionName));
        services.AddSingleton(new BackgroundServiceDescriptor(FinancialDocumentReconciliationProcessor.ServiceName));
        services.AddHostedService<FinancialDocumentReconciliationProcessor>();

        return services;
    }
}
