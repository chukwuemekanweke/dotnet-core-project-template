using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace BackendProjectTemplate.WebAPI.IntegrationTests;

[CollectionDefinition(nameof(ContainersCollection))]
public sealed class ContainersCollection : ICollectionFixture<ContainersFixture>;

public sealed class ContainersFixture : IAsyncLifetime
{
    public PostgreSqlContainer Postgres { get; private set; } = default!;
    public RedisContainer Redis { get; private set; } = default!;
    public string PostgresConnectionString { get; private set; } = string.Empty;
    public string RedisConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        try
        {
            var reuse = ReusableContainerConfiguration.Create();
            var databaseName = reuse.Enabled
                ? "backend_template_webapi_tests"
                : $"backend_template_webapi_tests_{Guid.CreateVersion7():N}";

            var postgresBuilder = new PostgreSqlBuilder("postgres:15.1")
                .WithDatabase(databaseName)
                .WithUsername("postgres")
                .WithPassword("postgres");
            var redisBuilder = new RedisBuilder("redis:7.0");

            if (reuse.Enabled)
            {
                postgresBuilder = postgresBuilder
                    .WithReuse(true)
                    .WithLabel("com.backend-template.test-reuse", "true")
                    .WithLabel("com.backend-template.test-reuse.scope", reuse.Scope)
                    .WithLabel("com.backend-template.test-reuse.project", reuse.Project)
                    .WithLabel("com.backend-template.test-reuse.dependency", "postgres")
                    .WithLabel("com.backend-template.test-reuse.version", reuse.Version);
                redisBuilder = redisBuilder
                    .WithReuse(true)
                    .WithLabel("com.backend-template.test-reuse", "true")
                    .WithLabel("com.backend-template.test-reuse.scope", reuse.Scope)
                    .WithLabel("com.backend-template.test-reuse.project", reuse.Project)
                    .WithLabel("com.backend-template.test-reuse.dependency", "redis")
                    .WithLabel("com.backend-template.test-reuse.version", reuse.Version);
            }

            Postgres = postgresBuilder.Build();
            Redis = redisBuilder.Build();

            await Task.WhenAll(Postgres.StartAsync(), Redis.StartAsync());

            if (reuse.Enabled)
            {
                await ResetReusableStateAsync(databaseName);
            }

            PostgresConnectionString = Postgres.GetConnectionString();
            RedisConnectionString = Redis.GetConnectionString();
        }
        catch (Exception exception) when (exception.GetType().FullName?.Contains("DockerUnavailableException", StringComparison.Ordinal) == true)
        {
            throw new InvalidOperationException(
                "Docker is unavailable. WebAPI integration tests require Docker and are never skipped; start Docker and re-run.",
                exception);
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        var tasks = new List<Task>(2);

        if (Redis is not null)
        {
            tasks.Add(Redis.DisposeAsync().AsTask());
        }

        if (Postgres is not null)
        {
            tasks.Add(Postgres.DisposeAsync().AsTask());
        }

        if (tasks.Count > 0)
        {
            await Task.WhenAll(tasks);
        }
    }

    private async Task ResetReusableStateAsync(string databaseName)
    {
        var dropDatabase = await Postgres.ExecAsync(
            ["psql", "--username", "postgres", "--dbname", "postgres", "--set", "ON_ERROR_STOP=1", "--command", $"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE);"]);
        if (dropDatabase.ExitCode != 0)
        {
            throw new InvalidOperationException($"Unable to reset the reusable PostgreSQL database: {dropDatabase.Stderr}");
        }

        var createDatabase = await Postgres.ExecAsync(
            ["psql", "--username", "postgres", "--dbname", "postgres", "--set", "ON_ERROR_STOP=1", "--command", $"CREATE DATABASE \"{databaseName}\";"]);
        if (createDatabase.ExitCode != 0)
        {
            throw new InvalidOperationException($"Unable to recreate the reusable PostgreSQL database: {createDatabase.Stderr}");
        }

        var flushRedis = await Redis.ExecAsync(["redis-cli", "FLUSHALL"]);
        if (flushRedis.ExitCode != 0)
        {
            throw new InvalidOperationException($"Unable to reset reusable Redis state: {flushRedis.Stderr}");
        }
    }
}
