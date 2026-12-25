using BackendProjectTemplate.DatabaseMigrator.IntegrationTests.Infrastructure;
using Shouldly;

namespace BackendProjectTemplate.DatabaseMigrator.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class When_MigratingHistoricalRenewalPayers_Should(PostgresFixture fixture) : IAsyncLifetime
{
    private const string Previous = "20261213182656_ImplementAsynchronousExports";
    private const string RenewalId = "019a9c00-0000-7000-8000-0000000000e1";
    private const string PaymentId = "019a9c00-0000-7000-8000-0000000000e2";
    private readonly MigrationDatabase _database = fixture.CreateDatabase();

    public async Task InitializeAsync()
    {
        var run = await MigratorProcess.RunAsync(_database.ConnectionString);
        run.ExitCode.ShouldBe(0, run.Output);
        await _database.MigrateToAsync(Previous);
        await _database.ExecuteAsync($"""
            SET session_replication_role = replica;
            {SubscriptionParentRows.InsertSql}
            INSERT INTO payments."SubscriptionRenewals" (
                "Id", "TenantId", "SubscriptionId", "BillingAccountId", "BillingInterval", "CurrencyId",
                "ExpectedPrice", "TargetPeriodStartUtc", "TargetPeriodEndUtc", "Status", "ReminderSequenceSent",
                "CreatedAtUtc", "UpdatedAtUtc", "IsDeleted")
            SELECT '{RenewalId}', '{SubscriptionParentRows.TenantId}', '{SubscriptionParentRows.SubscriptionId}',
                   '{SubscriptionParentRows.BillingAccountId}', 1, "Id", 12, '2026-12-01T00:00:00Z', '2027-01-01T00:00:00Z', 1, 0,
                   '2026-12-01T00:00:00Z', NOW(), false FROM payments."Currencies" WHERE "CurrencyCode" = 'NGN';
            SET session_replication_role = origin;
            """);
    }

    public Task DisposeAsync() => _database.DropAsync();

    [Fact]
    public async Task RejectMissingEvidenceThenRecoverFromThePaidPeriodAndRollBack()
    {
        var rejected = await MigratorProcess.RunAsync(_database.ConnectionString);
        rejected.ExitCode.ShouldBe(1);
        rejected.Output.ShouldContain(RenewalId);
        await _database.ExecuteAsync($"""
            SET session_replication_role = replica;
            INSERT INTO payments."PaymentTransactions" (
                "Id", "Amount", "CountryId", "CreatedAtUtc", "CompletedAtUtc", "CurrencyId", "InitiatedByUserId",
                "IsDeleted", "MerchantReference", "PaymentIntent", "PaymentMethodType", "PaymentProviderId", "PaymentStatus",
                "ProviderPayloadMetadata", "StakeholderId", "TenantId", "UpdatedAtUtc")
            SELECT '{PaymentId}', 12, gen_random_uuid(), '2026-11-01T00:00:00Z', '2026-11-01T00:00:00Z', "Id", gen_random_uuid(),
                   false, 'legacy_paid_term', 2, 3, gen_random_uuid(), 3, jsonb_build_object(),
                   '{SubscriptionParentRows.StakeholderId}', '{SubscriptionParentRows.TenantId}', NOW()
              FROM payments."Currencies" WHERE "CurrencyCode" = 'NGN';
            INSERT INTO payments."SubscriptionPeriods" (
                "Id", "SubscriptionId", "PeriodStartUtc", "PeriodEndUtc", "PlanId", "PlanCode", "Price",
                "CurrencyId", "BillingInterval", "PaymentTransactionId", "ActivationSource", "OperationId",
                "CreatedAtUtc", "UpdatedAtUtc", "IsDeleted")
            SELECT gen_random_uuid(), '{SubscriptionParentRows.SubscriptionId}', '2026-11-01T00:00:00Z', '2026-12-01T00:00:00Z',
                   {SubscriptionParentRows.BasicPlanIdSql}, 'HISTORICAL', 12, "Id", 1, '{PaymentId}', 1, gen_random_uuid(),
                   NOW(), NOW(), false FROM payments."Currencies" WHERE "CurrencyCode" = 'NGN';
            SET session_replication_role = origin;
            """);
        var upgraded = await MigratorProcess.RunAsync(_database.ConnectionString);
        upgraded.ExitCode.ShouldBe(0, upgraded.Output);
        (await _database.ScalarAsync<string>($"""
            SELECT concat_ws('/', "PayerStakeholderId", "PayerSourcePaymentTransactionId", "PlanCode")
              FROM payments."SubscriptionRenewals" WHERE "Id" = '{RenewalId}' AND "PlanName" IS NULL
            """)).ShouldBe($"{SubscriptionParentRows.StakeholderId}/{PaymentId}/HISTORICAL");
        await _database.MigrateToAsync(Previous);
        (await _database.ScalarAsync<long>($"""
            SELECT count(*) FROM payments."SubscriptionRenewals" WHERE "Id" = '{RenewalId}'
            """)).ShouldBe(1);
    }

    [Fact]
    public async Task RejectOperationallyDeletedPayerEvidenceUntilItIsRemediated()
    {
        await InsertPaidPeriodEvidenceAsync(paymentDeleted: true, periodDeleted: true);
        await _database.ExecuteAsync($"""
            UPDATE stakeholders."Stakeholders" SET "IsDeleted" = true WHERE "Id" = '{SubscriptionParentRows.StakeholderId}';
            """);

        var deletedPayment = await MigratorProcess.RunAsync(_database.ConnectionString);
        deletedPayment.ExitCode.ShouldBe(1);
        deletedPayment.Output.ShouldContain(RenewalId);

        await _database.ExecuteAsync($"""
            UPDATE payments."PaymentTransactions" SET "IsDeleted" = false WHERE "Id" = '{PaymentId}';
            """);
        var deletedStakeholder = await MigratorProcess.RunAsync(_database.ConnectionString);
        deletedStakeholder.ExitCode.ShouldBe(1);
        deletedStakeholder.Output.ShouldContain(RenewalId);

        await _database.ExecuteAsync($"""
            UPDATE stakeholders."Stakeholders" SET "IsDeleted" = false WHERE "Id" = '{SubscriptionParentRows.StakeholderId}';
            """);
        var remediated = await MigratorProcess.RunAsync(_database.ConnectionString);
        remediated.ExitCode.ShouldBe(0, remediated.Output);
    }

    [Fact]
    public async Task PreserveDeletedEvidenceForACompletedHistoricalRenewal()
    {
        await InsertPaidPeriodEvidenceAsync(paymentDeleted: true, periodDeleted: true);
        await _database.ExecuteAsync($"""
            UPDATE payments."SubscriptionRenewals" SET "Status" = 7 WHERE "Id" = '{RenewalId}';
            UPDATE stakeholders."Stakeholders" SET "IsDeleted" = true WHERE "Id" = '{SubscriptionParentRows.StakeholderId}';
            """);

        var upgraded = await MigratorProcess.RunAsync(_database.ConnectionString);

        upgraded.ExitCode.ShouldBe(0, upgraded.Output);
        (await _database.ScalarAsync<string>($"""
            SELECT concat_ws('/', "PayerStakeholderId", "PayerSourcePaymentTransactionId")
              FROM payments."SubscriptionRenewals" WHERE "Id" = '{RenewalId}'
            """)).ShouldBe($"{SubscriptionParentRows.StakeholderId}/{PaymentId}");
    }

    private Task InsertPaidPeriodEvidenceAsync(bool paymentDeleted, bool periodDeleted) =>
        _database.ExecuteAsync($"""
            SET session_replication_role = replica;
            INSERT INTO payments."PaymentTransactions" (
                "Id", "Amount", "CountryId", "CreatedAtUtc", "CompletedAtUtc", "CurrencyId", "InitiatedByUserId",
                "IsDeleted", "MerchantReference", "PaymentIntent", "PaymentMethodType", "PaymentProviderId", "PaymentStatus",
                "ProviderPayloadMetadata", "StakeholderId", "TenantId", "UpdatedAtUtc")
            SELECT '{PaymentId}', 12, gen_random_uuid(), '2026-11-01T00:00:00Z', '2026-11-01T00:00:00Z', "Id", gen_random_uuid(),
                   {paymentDeleted.ToString().ToLowerInvariant()}, 'legacy_paid_term', 2, 3, gen_random_uuid(), 3, jsonb_build_object(),
                   '{SubscriptionParentRows.StakeholderId}', '{SubscriptionParentRows.TenantId}', NOW()
              FROM payments."Currencies" WHERE "CurrencyCode" = 'NGN';
            INSERT INTO payments."SubscriptionPeriods" (
                "Id", "SubscriptionId", "PeriodStartUtc", "PeriodEndUtc", "PlanId", "PlanCode", "Price",
                "CurrencyId", "BillingInterval", "PaymentTransactionId", "ActivationSource", "OperationId",
                "CreatedAtUtc", "UpdatedAtUtc", "IsDeleted")
            SELECT gen_random_uuid(), '{SubscriptionParentRows.SubscriptionId}', '2026-11-01T00:00:00Z', '2026-12-01T00:00:00Z',
                   {SubscriptionParentRows.BasicPlanIdSql}, 'HISTORICAL', 12, "Id", 1, '{PaymentId}', 1, gen_random_uuid(),
                   NOW(), NOW(), {periodDeleted.ToString().ToLowerInvariant()} FROM payments."Currencies" WHERE "CurrencyCode" = 'NGN';
            SET session_replication_role = origin;
            """);
}
