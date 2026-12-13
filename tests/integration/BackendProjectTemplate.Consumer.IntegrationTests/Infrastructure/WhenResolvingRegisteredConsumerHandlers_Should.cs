using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace BackendProjectTemplate.Consumer.IntegrationTests.Infrastructure;

[Collection(nameof(ContainersCollection))]
public sealed class WhenResolvingRegisteredConsumerHandlers_Should(ContainersFixture fixture)
    : ConsumerIntegrationTestBase(fixture)
{
    [Fact]
    public void ResolveEveryHandler()
    {
        using var scope = CreateScope();
        var handlerTypes = typeof(Program).Assembly
            .GetTypes()
            .Where(type =>
                type is { IsClass: true, IsAbstract: false, IsPublic: true } &&
                type.Name.EndsWith("Handler", StringComparison.Ordinal) &&
                type.Namespace?.StartsWith("BackendProjectTemplate.Consumer", StringComparison.Ordinal) == true)
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .ToArray();

        handlerTypes.ShouldNotBeEmpty();

        foreach (var handlerType in handlerTypes)
        {
            scope.ServiceProvider.GetRequiredService(handlerType).ShouldNotBeNull();
        }
    }
}
