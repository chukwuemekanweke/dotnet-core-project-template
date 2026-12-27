using BackendProjectTemplate.DatabaseMigrator.IntegrationTests.Infrastructure;
using BackendProjectTemplate.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Shouldly;

namespace BackendProjectTemplate.DatabaseMigrator.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class When_RunningMigrator_WithDatabaseBeforeFinancialDocumentWorkflows_Should(PostgresFixture fixture) : IAsyncLifetime
{
    private const string FinancialDocumentsMigrationId = "20261210173159_AddFinancialDocumentsDomain";
    private const string RenewalId = "019a9c00-0000-7000-8000-0000000000c1";
    private const string PaymentId = "019a9c00-0000-7000-8000-0000000000c2";

    private readonly MigrationDatabase _database = fixture.CreateDatabase();

    public async Task InitializeAsync()
    {
        var firstRun = await MigratorProcess.RunAsync(_database.ConnectionString);
        firstRun.ExitCode.ShouldBe(0, firstRun.Output);

        // Roll back to the BE-DOC-01 schema through the workflow migration's own Down.
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_database.ConnectionString).Options;
        await using (var context = new AppDbContext(options))
        {
            await context.GetService<IMigrator>().MigrateAsync(FinancialDocumentsMigrationId);
        }

        (await _database.TableExistsAsync("financial_documents", "TenantSettings")).ShouldBeFalse();
        (await CountWorkflowTriggersAsync()).ShouldBe(0);

        // A renewal created before the collection deadline was persisted.
        await _database.ExecuteAsync($"""
            SET session_replication_role = replica;
            {SubscriptionParentRows.InsertSql}
            INSERT INTO payments."SubscriptionRenewals" (
                "Id", "BillingAccountId", "BillingInterval", "CreatedAtUtc", "CurrencyId", "ExpectedPrice", "IsDeleted",
                "ReminderSequenceSent", "Status", "SubscriptionId", "TargetPeriodEndUtc", "TargetPeriodStartUtc",
                "TenantId", "UpdatedAtUtc")
            VALUES
                ('{RenewalId}', '{SubscriptionParentRows.BillingAccountId}', 1, NOW(), (SELECT "Id" FROM payments."Currencies" WHERE "CurrencyCode" = 'NGN'), 500000, FALSE, 0, 1,
                 '{SubscriptionParentRows.SubscriptionId}', NOW() + INTERVAL '1 month', NOW(),
                 '{SubscriptionParentRows.TenantId}', NOW());
            INSERT INTO payments."PaymentTransactions" (
                "Id", "Amount", "CountryId", "CreatedAtUtc", "CompletedAtUtc", "CurrencyId", "InitiatedByUserId",
                "IsDeleted", "MerchantReference", "PaymentIntent", "PaymentMethodType", "PaymentProviderId", "PaymentStatus",
                "ProviderPayloadMetadata", "StakeholderId", "TenantId", "UpdatedAtUtc")
            SELECT '{PaymentId}', 500000, gen_random_uuid(), NOW() - INTERVAL '1 month', NOW() - INTERVAL '1 month',
                   "Id", gen_random_uuid(), false, 'legacy_renewal_period', 2, 3, gen_random_uuid(), 3, jsonb_build_object(),
                   '{SubscriptionParentRows.StakeholderId}', '{SubscriptionParentRows.TenantId}', NOW()
              FROM payments."Currencies" WHERE "CurrencyCode" = 'NGN';
            INSERT INTO payments."SubscriptionPeriods" (
                "Id", "SubscriptionId", "PeriodStartUtc", "PeriodEndUtc", "PlanId", "PlanCode", "Price",
                "CurrencyId", "BillingInterval", "PaymentTransactionId", "ActivationSource", "OperationId",
                "CreatedAtUtc", "UpdatedAtUtc", "IsDeleted")
            SELECT gen_random_uuid(), '{SubscriptionParentRows.SubscriptionId}', NOW() - INTERVAL '1 month', NOW(),
                   {SubscriptionParentRows.BasicPlanIdSql}, 'BASIC', 500000, "Id", 1, '{PaymentId}', 1, gen_random_uuid(),
                   NOW(), NOW(), false FROM payments."Currencies" WHERE "CurrencyCode" = 'NGN';
            SET session_replication_role = origin;
            """);
    }

    public Task DisposeAsync() => _database.DropAsync();

    [Fact]
    public async Task AddWorkflowSchemaWithoutInventingDeadlinesForExistingRenewals()
    {
        // When
        var result = await MigratorProcess.RunAsync(_database.ConnectionString);

        // Then
        result.ExitCode.ShouldBe(0, result.Output);
        (await _database.GetAppliedMigrationIdsAsync()).ShouldBe(MigrationDatabase.ExpectedMigrationIds);
        (await _database.TableExistsAsync("financial_documents", "TenantSettings")).ShouldBeTrue();
        (await CountWorkflowTriggersAsync()).ShouldBe(2);
        (await _database.ScalarAsync<long>($"""
            SELECT COUNT(*) FROM payments."SubscriptionRenewals" WHERE "Id" = '{RenewalId}' AND "CollectionDeadlineUtc" IS NULL
            """)).ShouldBe(1);
    }

    private Task<long> CountWorkflowTriggersAsync() =>
        _database.ScalarAsync<long>("""
            SELECT COUNT(*) FROM pg_trigger
            WHERE NOT tgisinternal AND tgname IN ('TR_FinancialDocuments_WorkflowInvoices', 'TR_FinancialDocuments_WorkflowReceipts')
            """);
}
