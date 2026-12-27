using BackendProjectTemplate.DatabaseMigrator.IntegrationTests.Infrastructure;
using BackendProjectTemplate.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Shouldly;

namespace BackendProjectTemplate.DatabaseMigrator.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class When_RunningMigrator_WithDatabaseBeforeFinancialDocuments_Should(PostgresFixture fixture) : IAsyncLifetime
{
    private const string PreviousMigrationId = "20261203213647_AddBillingReminderEmailPreference";
    private const string PaymentId = "019a9c00-0000-7000-8000-0000000000b1";
    private const string PurchaseId = "019a9c00-0000-7000-8000-0000000000b2";

    private readonly MigrationDatabase _database = fixture.CreateDatabase();

    public async Task InitializeAsync()
    {
        var firstRun = await MigratorProcess.RunAsync(_database.ConnectionString);
        firstRun.ExitCode.ShouldBe(0, firstRun.Output);

        // Roll the schema back to the deployed state through the migration's own Down, which must also remove
        // the integrity triggers and functions it created.
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_database.ConnectionString).Options;
        await using (var context = new AppDbContext(options))
        {
            await context.GetService<IMigrator>().MigrateAsync(PreviousMigrationId);
        }

        (await _database.TableExistsAsync("financial_documents", "Invoices")).ShouldBeFalse();
        (await CountIntegrityRoutinesAsync()).ShouldBe(0);

        // Existing payment and purchase rows the new alternate keys and foreign keys must accept.
        await _database.ExecuteAsync($"""
            SET session_replication_role = replica;
            {SubscriptionParentRows.InsertSql}
            INSERT INTO payments."PaymentTransactions" (
                "Id", "Amount", "CountryId", "CreatedAtUtc", "CurrencyId", "InitiatedByUserId", "IsDeleted",
                "MerchantReference", "PaymentIntent", "PaymentMethodType", "PaymentProviderId", "PaymentStatus",
                "ProviderPayloadMetadata", "ProviderReference", "StakeholderId", "TenantId", "UpdatedAtUtc")
            VALUES
                ('{PaymentId}', 500000, gen_random_uuid(), NOW(), (SELECT "Id" FROM payments."Currencies" WHERE "CurrencyCode" = 'NGN'), gen_random_uuid(), FALSE,
                 'pay_existing', 2, 0, gen_random_uuid(), 3, jsonb_build_object(), 'provider-ref', gen_random_uuid(),
                 gen_random_uuid(), NOW());
            INSERT INTO payments."SubscriptionPurchases" (
                "Id", "BillingAccountId", "BillingInterval", "CreatedAtUtc", "ExpectedAmount", "ExpectedCurrencyId",
                "InitiatedByStakeholderId", "IsDeleted", "OperationId", "PaymentTransactionId", "PlanCode", "PlanId",
                "RequestFingerprint", "SubscriptionId", "TenantId", "UpdatedAtUtc")
            VALUES
                ('{PurchaseId}', '{SubscriptionParentRows.BillingAccountId}', 1, NOW(), 500000, (SELECT "Id" FROM payments."Currencies" WHERE "CurrencyCode" = 'NGN'),
                 '{SubscriptionParentRows.StakeholderId}', FALSE, gen_random_uuid(), '{PaymentId}', 'STARTER_MONTHLY',
                 {SubscriptionParentRows.BasicPlanIdSql}, 'fp', '{SubscriptionParentRows.SubscriptionId}',
                 '{SubscriptionParentRows.TenantId}', NOW());
            SET session_replication_role = origin;
            """);
    }

    public Task DisposeAsync() => _database.DropAsync();

    [Fact]
    public async Task CreateTheFinancialDocumentSchemaWithoutDisturbingExistingRows()
    {
        // When
        var result = await MigratorProcess.RunAsync(_database.ConnectionString);

        // Then
        result.ExitCode.ShouldBe(0, result.Output);
        (await _database.GetAppliedMigrationIdsAsync()).ShouldBe(MigrationDatabase.ExpectedMigrationIds);
        (await _database.TableExistsAsync("financial_documents", "Invoices")).ShouldBeTrue();
        (await _database.TableExistsAsync("financial_documents", "Receipts")).ShouldBeTrue();
        (await _database.TableExistsAsync("financial_documents", "TenantSettings")).ShouldBeTrue();
        (await _database.TableExistsAsync("financial_documents", "ReconciliationRequests")).ShouldBeTrue();
        (await CountIntegrityRoutinesAsync()).ShouldBe(8);
        (await _database.ScalarAsync<long>("""
            SELECT COUNT(*) FROM pg_trigger WHERE NOT tgisinternal AND tgname LIKE 'TR_FinancialDocuments_%'
            """)).ShouldBe(10);
        (await _database.ScalarAsync<long>($"""
            SELECT COUNT(*) FROM payments."SubscriptionPurchases" WHERE "Id" = '{PurchaseId}' AND "PaymentTransactionId" = '{PaymentId}'
            """)).ShouldBe(1);
    }

    private Task<long> CountIntegrityRoutinesAsync() =>
        _database.ScalarAsync<long>("""
            SELECT COUNT(*) FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
            WHERE n.nspname = 'financial_documents'
            """);
}
