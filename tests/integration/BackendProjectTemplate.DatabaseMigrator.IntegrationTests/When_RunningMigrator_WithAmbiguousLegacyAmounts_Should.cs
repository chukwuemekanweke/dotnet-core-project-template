using BackendProjectTemplate.DatabaseMigrator.IntegrationTests.Infrastructure;
using Shouldly;

namespace BackendProjectTemplate.DatabaseMigrator.IntegrationTests;

/// <summary>
/// An amount whose representation cannot be proven (its currency has no supported precision, or it is not a whole
/// minor unit) stops the monetary migration with the offending rows named. Nothing is converted or guessed.
/// </summary>
[Collection(nameof(PostgresCollection))]
public sealed class When_RunningMigrator_WithAmbiguousLegacyAmounts_Should(PostgresFixture fixture) : IAsyncLifetime
{
    private const string UnknownCurrencyPaymentId = "019a9c00-0000-7000-8000-0000000000e1";
    private const string FractionalPaymentId = "019a9c00-0000-7000-8000-0000000000e2";

    private readonly MigrationDatabase _database = fixture.CreateDatabase();

    public async Task InitializeAsync()
    {
        var firstRun = await MigratorProcess.RunAsync(_database.ConnectionString);
        firstRun.ExitCode.ShouldBe(0, firstRun.Output);
        await _database.MigrateToAsync(When_RunningMigrator_WithLegacyMinorUnitAmounts_Should.PreviousMigrationId);

        await _database.ExecuteAsync($"""
            SET session_replication_role = replica;
            INSERT INTO payments."PaymentTransactions" (
                "Id", "Amount", "CountryId", "CreatedAtUtc", "CurrencyId", "InitiatedByUserId", "IsDeleted",
                "MerchantReference", "PaymentIntent", "PaymentMethodType", "PaymentProviderId", "PaymentStatus",
                "ProviderPayloadMetadata", "StakeholderId", "TenantId", "UpdatedAtUtc")
            VALUES
                ('{UnknownCurrencyPaymentId}', 150050, gen_random_uuid(), NOW(), gen_random_uuid(), gen_random_uuid(), FALSE,
                 'orphan', 1, 1, gen_random_uuid(), 1, jsonb_build_object(), gen_random_uuid(), gen_random_uuid(), NOW()),
                ('{FractionalPaymentId}', 100.50, gen_random_uuid(), NOW(),
                 (SELECT "Id" FROM payments."Currencies" WHERE "CurrencyCode" = 'NGN'), gen_random_uuid(), FALSE,
                 'fractional', 1, 1, gen_random_uuid(), 1, jsonb_build_object(), gen_random_uuid(), gen_random_uuid(), NOW());
            SET session_replication_role = origin;
            """);
    }

    public Task DisposeAsync() => _database.DropAsync();

    [Fact]
    public async Task StopWithoutConvertingAndNameTheRows()
    {
        // When the database holds an amount with no resolvable currency
        var unresolved = await MigratorProcess.RunAsync(_database.ConnectionString);

        // Then
        unresolved.ExitCode.ShouldNotBe(0, unresolved.Output);
        unresolved.Output.ShouldContain(UnknownCurrencyPaymentId);
        await ThenNothingWasConvertedAsync();

        // When only a fractional (not whole minor unit) amount remains
        await _database.ExecuteAsync($"""DELETE FROM payments."PaymentTransactions" WHERE "Id" = '{UnknownCurrencyPaymentId}'""");
        var ambiguous = await MigratorProcess.RunAsync(_database.ConnectionString);

        // Then
        ambiguous.ExitCode.ShouldNotBe(0, ambiguous.Output);
        ambiguous.Output.ShouldContain(FractionalPaymentId);
        await ThenNothingWasConvertedAsync();
    }

    private async Task ThenNothingWasConvertedAsync()
    {
        (await _database.GetAppliedMigrationIdsAsync())
            .ShouldNotContain(When_RunningMigrator_WithLegacyMinorUnitAmounts_Should.MonetaryMigrationId);
        (await _database.ScalarAsync<decimal>($"""
            SELECT "Amount" FROM payments."PaymentTransactions" WHERE "Id" = '{FractionalPaymentId}'
            """)).ShouldBe(100.50m);
        (await _database.ScalarAsync<decimal>("""
            SELECT price."Price" FROM payments."SubscriptionPlanPrices" price
            INNER JOIN payments."SubscriptionPlans" plan ON plan."Id" = price."PlanId"
            WHERE plan."Code" = 'BASIC' AND price."BillingInterval" = 1
            """)).ShouldBe(500000m);
    }
}
