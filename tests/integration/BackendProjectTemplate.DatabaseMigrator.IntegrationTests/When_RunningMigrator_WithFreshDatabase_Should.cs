using BackendProjectTemplate.DatabaseMigrator.IntegrationTests.Infrastructure;
using Shouldly;

namespace BackendProjectTemplate.DatabaseMigrator.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class When_RunningMigrator_WithFreshDatabase_Should(PostgresFixture fixture) : IAsyncLifetime
{
    private readonly MigrationDatabase _database = fixture.CreateDatabase();

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => _database.DropAsync();

    [Fact]
    public async Task CreateMigrateSeedAndExitWithZero()
    {
        // When
        var result = await MigratorProcess.RunAsync(_database.ConnectionString);

        // Then
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("Database migration completed successfully");
        result.Output.ShouldNotContain($"Password={_database.Password}", Case.Insensitive);
        (await _database.GetAppliedMigrationIdsAsync()).ShouldBe(MigrationDatabase.ExpectedMigrationIds);
        (await _database.CountAsync("""authentication."Roles" """)).ShouldBeGreaterThan(0);
        (await _database.CountAsync("""reference_data."Countries" """)).ShouldBeGreaterThan(0);
        (await _database.CountAsync("""payments."SubscriptionPlans" """)).ShouldBeGreaterThan(0);
        (await _database.CountAsync("""notifications."EmailNotificationTemplates" """)).ShouldBe(40);
        (await _database.ScalarAsync<long>("""
            SELECT COUNT(*)
            FROM notifications."EmailNotificationTemplates"
            WHERE "NotificationType" = 11
              AND "Language" IN ('en', 'fr')
              AND "Preheader" <> ''
            """)).ShouldBe(2);
        (await _database.ScalarAsync<long>("""
            SELECT COUNT(*)
            FROM information_schema.columns
            WHERE table_schema = 'notifications'
              AND table_name = 'EmailNotificationLogs'
              AND column_name IN ('TemplateVersion', 'BrandKey')
            """)).ShouldBe(0);
    }

    [Fact]
    public async Task SeedThreePackagesEachWithMonthlyAndAnnualPricesAndCardContent()
    {
        // When
        var result = await MigratorProcess.RunAsync(_database.ConnectionString);

        // Then
        result.ExitCode.ShouldBe(0, result.Output);
        var packages = await _database.ScalarAsync<string>("""
            SELECT string_agg(p."Code" || ':' || trim_scale(m."Price") || ':' || trim_scale(y."Price") || ':' || cardinality(p."Features"), ',' ORDER BY m."Price")
            FROM payments."SubscriptionPlans" p
            INNER JOIN payments."SubscriptionPlanPrices" m ON m."PlanId" = p."Id" AND m."BillingInterval" = 1
            INNER JOIN payments."SubscriptionPlanPrices" y ON y."PlanId" = p."Id" AND y."BillingInterval" = 2
            WHERE p."IsActive" AND p."Description" IS NOT NULL
            """);
        packages.ShouldBe("BASIC:5000:50000:3,STANDARD:15000:150000:4,PREMIUM:40000:400000:4");
        (await _database.ScalarAsync<long>("""
            SELECT COUNT(*) FROM payments."SubscriptionPlans" WHERE "Code" IN ('STARTER_MONTHLY', 'STARTER_YEARLY')
            """)).ShouldBe(0);
    }
}
