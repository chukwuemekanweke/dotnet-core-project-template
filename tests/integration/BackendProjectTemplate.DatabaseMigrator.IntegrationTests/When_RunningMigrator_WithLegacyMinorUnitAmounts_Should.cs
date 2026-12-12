using BackendProjectTemplate.DatabaseMigrator.IntegrationTests.Infrastructure;
using Shouldly;

namespace BackendProjectTemplate.DatabaseMigrator.IntegrationTests;

/// <summary>
/// Upgrades a database whose monetary columns still hold whole minor units. Each amount is converted using its own
/// currency's precision (NGN 150050 becomes 1500.50, XOF 1500 stays 1500), the subscription seed then finds nothing
/// to change, and rolling the migration back restores the original minor units exactly.
/// </summary>
[Collection(nameof(PostgresCollection))]
public sealed class When_RunningMigrator_WithLegacyMinorUnitAmounts_Should(PostgresFixture fixture) : IAsyncLifetime
{
    internal const string PreviousMigrationId = "20261211143225_AddFinancialDocumentReadIndexes";
    internal const string MonetaryMigrationId = "20261212094501_StandardizeMonetaryAmountsOnCurrencyValues";

    private const string XofCurrencyId = "019a9c00-0000-7000-8000-0000000000f1";
    private const string NairaPaymentId = "019a9c00-0000-7000-8000-0000000000f2";
    private const string CfaPaymentId = "019a9c00-0000-7000-8000-0000000000f3";
    private const string NairaWalletId = "019a9c00-0000-7000-8000-0000000000f4";
    private const string NairaWalletTransactionId = "019a9c00-0000-7000-8000-0000000000f5";

    private readonly MigrationDatabase _database = fixture.CreateDatabase();

    public async Task InitializeAsync()
    {
        var firstRun = await MigratorProcess.RunAsync(_database.ConnectionString);
        firstRun.ExitCode.ShouldBe(0, firstRun.Output);

        // Back to the minor-unit schema through the migration's own Down; the seeded NGN plan prices go back to kobo.
        await _database.MigrateToAsync(PreviousMigrationId);
        (await PlanPriceAsync("BASIC", 1)).ShouldBe(500000m);

        await _database.ExecuteAsync($"""
            SET session_replication_role = replica;
            INSERT INTO payments."Currencies" ("Id", "CurrencyCode", "CurrencyName", "IsActive", "IsDeleted", "CreatedAtUtc", "UpdatedAtUtc")
            VALUES ('{XofCurrencyId}', 'XOF', 'CFA franc', TRUE, FALSE, NOW(), NOW());
            INSERT INTO payments."PaymentTransactions" (
                "Id", "Amount", "AmountPaid", "CountryId", "CreatedAtUtc", "CurrencyId", "InitiatedByUserId", "IsDeleted",
                "MerchantReference", "PaymentIntent", "PaymentMethodType", "PaymentProviderId", "PaymentStatus",
                "ProviderPayloadMetadata", "StakeholderId", "TenantId", "UpdatedAtUtc")
            VALUES
                ('{NairaPaymentId}', 150050, 100025, gen_random_uuid(), NOW(),
                 (SELECT "Id" FROM payments."Currencies" WHERE "CurrencyCode" = 'NGN'), gen_random_uuid(), FALSE,
                 'legacy-ngn', 1, 1, gen_random_uuid(), 1, jsonb_build_object(), gen_random_uuid(), gen_random_uuid(), NOW()),
                ('{CfaPaymentId}', 1500, NULL, gen_random_uuid(), NOW(), '{XofCurrencyId}', gen_random_uuid(), FALSE,
                 'legacy-xof', 1, 1, gen_random_uuid(), 1, jsonb_build_object(), gen_random_uuid(), gen_random_uuid(), NOW());
            INSERT INTO payments."Wallets" ("Id", "Balance", "CreatedAtUtc", "CurrencyId", "IsDeleted", "StakeholderId", "TenantId", "UpdatedAtUtc")
            VALUES ('{NairaWalletId}', 250050, NOW(), (SELECT "Id" FROM payments."Currencies" WHERE "CurrencyCode" = 'NGN'),
                    FALSE, gen_random_uuid(), gen_random_uuid(), NOW());
            INSERT INTO payments."WalletTransactions" (
                "Id", "Amount", "CreatedAtUtc", "CurrencyId", "Description", "IsDeleted", "MerchantReference",
                "PaymentTransactionId", "TransactionCategory", "TransactionTitle", "TransactionType", "UpdatedAtUtc", "WalletId")
            VALUES ('{NairaWalletTransactionId}', 250050, NOW(), (SELECT "Id" FROM payments."Currencies" WHERE "CurrencyCode" = 'NGN'),
                    'Wallet funding', FALSE, 'legacy-ngn', '{NairaPaymentId}', 1, 'Wallet Funding', 1, NOW(), '{NairaWalletId}');
            SET session_replication_role = origin;
            """);
    }

    public Task DisposeAsync() => _database.DropAsync();

    [Fact]
    public async Task ConvertEachAmountByItsCurrencyPrecisionAndRollBackWithoutLoss()
    {
        // When
        var result = await MigratorProcess.RunAsync(_database.ConnectionString);

        // Then
        result.ExitCode.ShouldBe(0, result.Output);
        (await _database.GetAppliedMigrationIdsAsync()).ShouldBe(MigrationDatabase.ExpectedMigrationIds);
        (await AmountAsync("PaymentTransactions", "Amount", NairaPaymentId)).ShouldBe(1500.50m);
        (await AmountAsync("PaymentTransactions", "AmountPaid", NairaPaymentId)).ShouldBe(1000.25m);
        (await AmountAsync("PaymentTransactions", "Amount", CfaPaymentId)).ShouldBe(1500m);
        (await AmountAsync("Wallets", "Balance", NairaWalletId)).ShouldBe(2500.50m);
        (await AmountAsync("WalletTransactions", "Amount", NairaWalletTransactionId)).ShouldBe(2500.50m);
        (await PlanPriceAsync("BASIC", 1)).ShouldBe(5000m);
        (await PlanPriceAsync("PREMIUM", 2)).ShouldBe(400000m);
        (await _database.ScalarAsync<int>("""
            SELECT numeric_scale FROM information_schema.columns
            WHERE table_schema = 'payments' AND table_name = 'Wallets' AND column_name = 'Balance'
            """)).ShouldBe(9);

        // And the seed has nothing left to change on a second deploy.
        var pricesTouchedBefore = await SeededPriceUpdateStampAsync();
        var rerun = await MigratorProcess.RunAsync(_database.ConnectionString);
        rerun.ExitCode.ShouldBe(0, rerun.Output);
        (await SeededPriceUpdateStampAsync()).ShouldBe(pricesTouchedBefore);

        // When rolled back
        await _database.MigrateToAsync(PreviousMigrationId);

        // Then every converted amount is restored exactly.
        (await AmountAsync("PaymentTransactions", "Amount", NairaPaymentId)).ShouldBe(150050m);
        (await AmountAsync("PaymentTransactions", "AmountPaid", NairaPaymentId)).ShouldBe(100025m);
        (await AmountAsync("PaymentTransactions", "Amount", CfaPaymentId)).ShouldBe(1500m);
        (await AmountAsync("Wallets", "Balance", NairaWalletId)).ShouldBe(250050m);
        (await PlanPriceAsync("BASIC", 1)).ShouldBe(500000m);
    }

    private Task<decimal> AmountAsync(string table, string column, string id) =>
        _database.ScalarAsync<decimal>($"""SELECT "{column}" FROM payments."{table}" WHERE "Id" = '{id}'""");

    private Task<decimal> PlanPriceAsync(string planCode, int billingInterval) =>
        _database.ScalarAsync<decimal>($"""
            SELECT price."Price" FROM payments."SubscriptionPlanPrices" price
            INNER JOIN payments."SubscriptionPlans" plan ON plan."Id" = price."PlanId"
            WHERE plan."Code" = '{planCode}' AND price."BillingInterval" = {billingInterval}
            """);

    private Task<DateTime> SeededPriceUpdateStampAsync() =>
        _database.ScalarAsync<DateTime>("""SELECT MAX("UpdatedAtUtc") FROM payments."SubscriptionPlanPrices" """);
}
