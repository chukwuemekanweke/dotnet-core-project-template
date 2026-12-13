using BackendProjectTemplate.Application;
using BackendProjectTemplate.Infrastructure.Configuration;
using BackendProjectTemplate.Infrastructure.Messaging;
using BackendProjectTemplate.Infrastructure.Observability;
using BackendProjectTemplate.Infrastructure.Payments;
using BackendProjectTemplate.Infrastructure.Persistence;
using BackendProjectTemplate.Infrastructure.Storage;
using BackendProjectTemplate.Jobs;
using BackendProjectTemplate.Jobs.Authentication;
using BackendProjectTemplate.Jobs.Exports;
using BackendProjectTemplate.Jobs.FinancialDocuments;
using BackendProjectTemplate.Jobs.HealthChecks;
using BackendProjectTemplate.Jobs.Infrastructure.BackgroundServices;
using BackendProjectTemplate.Jobs.Kyc;
using BackendProjectTemplate.Jobs.Observability;
using BackendProjectTemplate.Jobs.OutboxProcessing;
using BackendProjectTemplate.Jobs.Payments;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;

var builder = WebApplication.CreateBuilder(args);
builder.AddProductionSecrets(
    "BackendProjectTemplate.Jobs",
    ProductionSecrets.GetRequirements(builder.Configuration));

builder.Services.Configure<HostOptions>(options =>
    options.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.Ignore);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddBackgroundServiceReadinessTracking();
builder.Services.AddApplication();
builder.Services.AddCustomTelemetryContext();
builder.Services.AddPostgresWritePersistence(builder.Configuration);
builder.Services.AddPostgresReadPersistence(builder.Configuration);
builder.Services.AddPaymentServices(builder.Configuration);
builder.Services.AddObjectStorage(builder.Configuration);
builder.Services.AddTransactionalOutbox();
builder.Services.AddRabbitMqOutboxDispatching(builder.Configuration, builder.Environment.EnvironmentName);
builder.Services.AddOutboxMessageProcessing(builder.Configuration);
builder.Services.AddIpAddressLocationEnrichment(builder.Configuration);
builder.Services.AddPaymentReconciliation(builder.Configuration);
builder.Services.AddFinancialDocumentReconciliation(builder.Configuration);
builder.Services.AddKycReconciliation(builder.Configuration);
builder.Services.AddExportMaintenance(builder.Configuration);
builder.Services.AddJobsHealthChecks();
builder.Services.AddJobsOpenTelemetry(builder.Configuration);

var app = builder.Build();

app.MapHealthChecks("/health/readiness", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("readiness")
});

app.MapHealthChecks("/health/liveness", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("liveness")
});

app.MapGet("/", () => Results.Ok(new
{
    Service = "BackendProjectTemplate.Jobs",
    Status = "Running"
}))
.ExcludeFromDescription();

await app.RunAsync();

public partial class Program;
