using BackendProjectTemplate.DatabaseMigrator.IntegrationTests.Infrastructure;
using Shouldly;

namespace BackendProjectTemplate.DatabaseMigrator.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class When_RunningMigrator_WithDatabaseBeforeEmailRenderingHardening_Should(PostgresFixture fixture) : IAsyncLifetime
{
    private const string MigrationId = "20261203203336_HardenEmailNotificationRendering";

    private readonly MigrationDatabase _database = fixture.CreateDatabase();

    public async Task InitializeAsync()
    {
        var firstRun = await MigratorProcess.RunAsync(_database.ConnectionString);
        firstRun.ExitCode.ShouldBe(0, firstRun.Output);

        // Return the schema to the state that is already deployed, before this migration existed.
        await _database.ExecuteAsync($"""
            ALTER TABLE notifications."EmailNotificationTemplates" DROP COLUMN "Preheader";
            ALTER TABLE notifications."EmailNotificationLogs"
                DROP COLUMN "FailureCategory",
                DROP COLUMN "SuppressionReason",
                DROP COLUMN "SuppressedAtUtc";
            DELETE FROM public."__EFMigrationsHistory" WHERE "MigrationId" = '{MigrationId}';
            """);
    }

    public Task DisposeAsync() => _database.DropAsync();

    [Fact]
    public async Task AddOnlyTheRetainedEmailLogColumnsAndBackfillPreheaders()
    {
        // When
        var result = await MigratorProcess.RunAsync(_database.ConnectionString);

        // Then
        result.ExitCode.ShouldBe(0, result.Output);
        (await _database.GetAppliedMigrationIdsAsync()).ShouldBe(MigrationDatabase.ExpectedMigrationIds);
        (await EmailLogColumnsAsync()).ShouldBe("FailureCategory,SuppressedAtUtc,SuppressionReason");
        (await _database.ScalarAsync<long>("""
            SELECT COUNT(*) FROM notifications."EmailNotificationTemplates" WHERE "Preheader" = ''
            """)).ShouldBe(0);
    }

    private Task<string?> EmailLogColumnsAsync() =>
        _database.ScalarAsync<string>("""
            SELECT string_agg(column_name, ',' ORDER BY column_name)
            FROM information_schema.columns
            WHERE table_schema = 'notifications'
              AND table_name = 'EmailNotificationLogs'
              AND column_name IN ('FailureCategory', 'SuppressionReason', 'SuppressedAtUtc', 'TemplateVersion', 'BrandKey')
            """);
}
