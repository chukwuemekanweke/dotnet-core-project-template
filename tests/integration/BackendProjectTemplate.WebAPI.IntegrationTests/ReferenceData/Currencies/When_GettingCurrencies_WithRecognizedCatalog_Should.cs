using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Infrastructure.Persistence;
using BackendProjectTemplate.WebAPI.IntegrationTests.Subscriptions.AdminSubscriptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using System.Net;
using System.Text.Json;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ReferenceData.Currencies;

/// <summary>
/// Reads the currency directory as a signed-in user without any administrative role. The catalog holds a
/// zero-decimal, a deactivated two-decimal and an unlisted currency, none of which has a plan, payment or
/// revenue, so the directory is shown to be independent of commercial history.
/// </summary>
[Collection(nameof(ContainersCollection))]
public sealed class When_GettingCurrencies_WithRecognizedCatalog_Should(ContainersFixture fixture)
    : AdminSubscriptionIntegrationTestBase(fixture)
{
    private readonly List<Guid> _createdCurrencyIds = [];
    private Guid _zeroDecimalId;
    private Guid _deactivatedId;
    private Guid _unlistedId;
    private string _unlistedCode = string.Empty;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _zeroDecimalId = await EnsureCurrencyAsync("XOF", "West African CFA franc", isActive: true);
        _deactivatedId = await EnsureCurrencyAsync("GBP", "Pound Sterling", isActive: false);
        // No code with an authoritative exponent starts with Q, and other tests' random hex codes never contain it.
        _unlistedCode = "Q" + string.Concat(Guid.CreateVersion7().ToString("N")[^2..].Select(character => (char)('A' + Convert.ToInt32(character.ToString(), 16))));
        _unlistedId = await EnsureCurrencyAsync(_unlistedCode, "Unlisted Test Currency", isActive: true);
    }

    public override async Task DisposeAsync()
    {
        using (var scope = CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await dbContext.Currencies.IgnoreQueryFilters()
                .Where(item => _createdCurrencyIds.Contains(item.Id))
                .ExecuteDeleteAsync();
        }

        await base.DisposeAsync();
    }

    [Fact]
    public async Task ListRecognizedCurrenciesInCodeOrderWithAuthoritativeExponentsOnlyToSignedInUsers()
    {
        // Given / When: anonymous callers are rejected.
        using (var anonymous = await Client.GetAsync(EndpointUrl.Currencies.V1))
        {
            anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        // When: a signed-in user with no administrative role reads the directory.
        await AuthenticateAsync();
        using var response = await Client.GetAsync(EndpointUrl.Currencies.V1);

        // Then
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var items = document.RootElement.EnumerateArray().ToList();
        items.ShouldAllBe(item => item.EnumerateObject().Select(property => property.Name)
            .SequenceEqual(new[] { "currencyId", "currencyCode", "name", "minorUnitExponent", "isActive" }));
        var codes = items.Select(item => item.GetProperty("currencyCode").GetString()!).ToList();
        codes.ShouldBe(codes.Order(StringComparer.Ordinal).ToList());
        codes.ShouldBeUnique();

        var zeroDecimal = Single(items, _zeroDecimalId);
        zeroDecimal.GetProperty("currencyCode").GetString().ShouldBe("XOF");
        zeroDecimal.GetProperty("minorUnitExponent").GetInt32().ShouldBe(0);

        var deactivated = Single(items, _deactivatedId);
        deactivated.GetProperty("minorUnitExponent").GetInt32().ShouldBe(2);
        deactivated.GetProperty("isActive").GetBoolean().ShouldBeFalse();

        var unlisted = Single(items, _unlistedId);
        unlisted.GetProperty("currencyCode").GetString().ShouldBe(_unlistedCode);
        unlisted.GetProperty("name").GetString().ShouldBe("Unlisted Test Currency");
        unlisted.GetProperty("minorUnitExponent").ValueKind.ShouldBe(JsonValueKind.Null);
        unlisted.GetProperty("isActive").GetBoolean().ShouldBeTrue();

        // Then: the order is stable across requests.
        using var repeat = await Client.GetAsync(EndpointUrl.Currencies.V1);
        using var repeatDocument = JsonDocument.Parse(await repeat.Content.ReadAsStringAsync());
        repeatDocument.RootElement.EnumerateArray().Select(item => item.GetProperty("currencyId").GetGuid())
            .ShouldBe(items.Select(item => item.GetProperty("currencyId").GetGuid()));
    }

    private static JsonElement Single(IEnumerable<JsonElement> items, Guid currencyId) =>
        items.Single(item => item.GetProperty("currencyId").GetGuid() == currencyId);

    /// <summary>
    /// Reuses a currency that already exists under <paramref name="code"/> (setting the requested state for this
    /// test only when the test created it), otherwise creates one and removes it afterwards.
    /// </summary>
    private async Task<Guid> EnsureCurrencyAsync(string code, string name, bool isActive)
    {
        using var scope = CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var existing = await dbContext.Currencies.SingleOrDefaultAsync(item => item.CurrencyCode == code);
        if (existing is not null)
        {
            existing.IsActive.ShouldBe(isActive, $"Pre-existing {code} currency has an unexpected state.");
            return existing.Id;
        }

        var currency = Currency.Create(code, name, isActive);
        dbContext.Currencies.Add(currency);
        await dbContext.SaveChangesAsync();
        _createdCurrencyIds.Add(currency.Id);
        return currency.Id;
    }
}
