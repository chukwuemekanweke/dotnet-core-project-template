using BackendProjectTemplate.Application;
using BackendProjectTemplate.Consumer;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Infrastructure.Analytics;
using BackendProjectTemplate.Infrastructure.Authentication;
using BackendProjectTemplate.Infrastructure.Caching;
using BackendProjectTemplate.Infrastructure.Configuration;
using BackendProjectTemplate.Infrastructure.Kyc;
using BackendProjectTemplate.Infrastructure.Messaging;
using BackendProjectTemplate.Infrastructure.Notifications;
using BackendProjectTemplate.Infrastructure.Observability;
using BackendProjectTemplate.Infrastructure.Payments;
using BackendProjectTemplate.Infrastructure.Persistence;
using BackendProjectTemplate.Infrastructure.Storage;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;

var builder = WebApplication.CreateBuilder(args);
builder.AddProductionSecrets(
    "BackendProjectTemplate.Consumer",
    ProductionSecrets.GetRequirements());

builder.Services.Configure<HostOptions>(options =>
    options.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.Ignore);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddExportServices(builder.Configuration);
builder.Services.AddExportAuthorizationServices();
builder.Services.AddFinancialDocumentIssuance();
builder.Services.AddKycVerificationResultNormalization();
builder.Services.AddSingleton<WorkerReadinessState>();
builder.Services.AddPostgresWritePersistence(builder.Configuration);
builder.Services.AddPostgresReadPersistence(builder.Configuration);
builder.Services.AddIdentityUserManagement(builder.Configuration);
builder.Services.AddAuthenticationServices(builder.Configuration);
builder.Services.AddRedisCaching(builder.Configuration);
builder.Services.AddUserActivityAnalytics();
builder.Services.AddTransactionalOutbox();
builder.Services.AddNotificationServices(builder.Configuration, builder.Environment.IsDevelopment());
builder.Services.AddPaymentServices(builder.Configuration);
builder.Services.AddObjectStorage(builder.Configuration);
builder.Services.AddSubscribers(builder.Configuration, builder.Environment.EnvironmentName);
builder.Services.AddCustomTelemetryContext();
builder.Services
    .AddHealthChecks()
    .AddCheck<ConsumerReadinessHealthCheck>(
        "consumer-readiness",
        tags: ["readiness"])
    .AddCheck<ConsumerLivenessHealthCheck>(
        "consumer-liveness",
        tags: ["liveness"]);
builder.Services.AddBackendTelemetry(builder.Configuration);

var app = builder.Build();

app.MapPrometheusScrapingEndpoint("/metrics");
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
    Service = "BackendProjectTemplate.Consumer",
    Status = "Running"
}))
.ExcludeFromDescription();

await app.RunAsync();

public partial class Program;
