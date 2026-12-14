using BackendProjectTemplate.Application.FinancialDocuments;
using BackendProjectTemplate.Domain.Common.Authentication;
using BackendProjectTemplate.Domain.Payments.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StackExchange.Redis;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;

public sealed class CustomWebApplicationFactory(
    string postgresConnectionString,
    string redisConnectionString,
    bool useFakePaymentProviderServices = true,
    IReadOnlyDictionary<string, string?>? configurationOverrides = null,
    Action<IServiceCollection>? configureServices = null) : WebApplicationFactory<Program>
{
    public FakeGoogleIdentityTokenService GoogleIdentityTokenService { get; } = new();

    public HttpClient CreateStepUpAwareClient()
    {
        var handler = new StepUpMfaTestAuthorizationHandler(Services)
        {
            InnerHandler = Server.CreateHandler()
        };
        return new HttpClient(handler) { BaseAddress = new Uri("http://localhost") };
    }

    public HttpClient CreateRawClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false
    });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("IntegrationTests");

        builder.ConfigureAppConfiguration((_, configBuilder) =>
        {
            var configuration = new Dictionary<string, string?>
            {
                ["ConnectionStrings:PostgresWrite"] = postgresConnectionString,
                ["ConnectionStrings:PostgresRead"] = postgresConnectionString,
                ["ConnectionStrings:Redis"] = redisConnectionString,
                ["Database:InitializeOnStartup"] = "true",
                ["Jwt:Issuer"] = "integration-tests",
                ["Jwt:Audience"] = "integration-tests",
                ["Jwt:SigningKey"] = "integration-tests-signing-key-with-at-least-32-bytes",
                ["Authentication:Google:ClientIds:0"] = "integration-tests-google-client-id",
                ["Authentication:Google:Enabled"] = "true",
                ["Payments:Credo:BaseUrl"] = "https://credo.integration.local",
                ["Payments:Credo:PublicKey"] = "0PUB_test_public_key",
                ["Payments:Credo:SecretKey"] = "test_secret_key",
                ["Payments:Credo:CallbackUrl"] = "https://backend.integration.local/payments/webhooks/credo",
                ["Payments:SafeHaven:BaseUrl"] = "https://safehaven.integration.local",
                ["Payments:SafeHaven:ClientId"] = "integration-tests-client-id",
                ["Payments:SafeHaven:ClientAssertion"] = "integration-tests-client-assertion",
                ["Payments:SafeHaven:CallbackUrl"] = "https://backend.integration.local/payments/webhooks/safehaven",
                ["Payments:SafeHaven:AutoSweepAccountNumber"] = "1234567890",
                ["Payments:SafeHaven:ValidFor"] = "900",
                ["Payments:SafeHaven:SettlementBankCode"] = "090286",
                ["Payments:SafeHaven:SettlementAccountNumber"] = "9876543210",
                ["OpenTelemetry:ServiceName"] = "BackendProjectTemplate.WebAPI.Tests",
                ["OpenTelemetry:OtlpEndpoint"] = ""
            };

            if (configurationOverrides is not null)
            {
                foreach (var entry in configurationOverrides)
                {
                    configuration[entry.Key] = entry.Value;
                }
            }

            configBuilder.AddInMemoryCollection(configuration);
        });

        builder.ConfigureServices(services =>
        {
            services.Configure<FinancialDocumentIssuanceOptions>(options =>
            {
                options.IssuerName = "BackendProjectTemplate Integration Tests";
                options.IssuerCountryCode = "NG";
                options.ExplicitNoTaxApproved = true;
            });
            services.RemoveAll<IGoogleIdentityTokenService>();
            services.AddSingleton<IGoogleIdentityTokenService>(GoogleIdentityTokenService);

            if (useFakePaymentProviderServices)
            {
                services.RemoveAll<IPaymentProviderService>();
                services.AddScoped<IPaymentProviderService, FakeBachsPaymentProviderService>();
                services.AddScoped<IPaymentProviderService, FakeCredoPaymentProviderService>();
                services.AddScoped<IPaymentProviderService, FakeSafeHavenPaymentProviderService>();
            }
            else if (configurationOverrides is not null)
            {
                if (configurationOverrides.TryGetValue("Payments:SafeHaven:BaseUrl", out var safeHavenBaseUrl) &&
                    !string.IsNullOrWhiteSpace(safeHavenBaseUrl))
                {
                    services.AddHttpClient("payments-safehaven", client =>
                    {
                        client.BaseAddress = new Uri(safeHavenBaseUrl);
                        client.Timeout = TimeSpan.FromSeconds(10);
                    });
                }

                if (configurationOverrides.TryGetValue("Payments:Credo:BaseUrl", out var credoBaseUrl) &&
                    !string.IsNullOrWhiteSpace(credoBaseUrl))
                {
                    services.AddHttpClient("payments-credo", client =>
                    {
                        client.BaseAddress = new Uri(credoBaseUrl);
                        client.Timeout = TimeSpan.FromSeconds(10);
                    });
                }
            }

            services.RemoveAll<IConnectionMultiplexer>();
            services.RemoveAll<IDistributedCache>();

            var redisConfiguration = ConfigurationOptions.Parse(redisConnectionString);
            redisConfiguration.AbortOnConnectFail = false;
            var lazyMultiplexer = new Lazy<IConnectionMultiplexer>(() => ConnectionMultiplexer.Connect(redisConfiguration));
            services.AddSingleton<IConnectionMultiplexer>(_ => lazyMultiplexer.Value);
            services.AddStackExchangeRedisCache(options =>
            {
                options.ConnectionMultiplexerFactory = () => Task.FromResult(lazyMultiplexer.Value);
            });

            configureServices?.Invoke(services);
        });
    }
}
