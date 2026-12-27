using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using Testcontainers.Redis;

namespace BackendProjectTemplate.Jobs.IntegrationTests.Infrastructure;

[CollectionDefinition(nameof(ContainersCollection))]
public sealed class ContainersCollection : ICollectionFixture<ContainersFixture>;

public sealed class ContainersFixture : IAsyncLifetime
{
    public PostgreSqlContainer Postgres { get; private set; } = default!;
    public RabbitMqContainer RabbitMq { get; private set; } = default!;
    public RedisContainer Redis { get; private set; } = default!;
    public string PostgresConnectionString { get; private set; } = string.Empty;
    public string RedisConnectionString { get; private set; } = string.Empty;
    public string RabbitMqHostName { get; private set; } = string.Empty;
    public int RabbitMqPort { get; private set; }
    public string RabbitMqUserName => RabbitMqBuilder.DefaultUsername;
    public string RabbitMqPassword => RabbitMqBuilder.DefaultPassword;
    public string RabbitMqVirtualHost => "/";

    public async Task InitializeAsync()
    {
        try
        {
            var reuse = ReusableContainerConfiguration.Create();
            var databaseName = reuse.Enabled
                ? "backend_template_jobs_tests"
                : $"backend_template_jobs_tests_{Guid.CreateVersion7():N}";

            var postgresBuilder = new PostgreSqlBuilder("postgres:15.1")
                .WithDatabase(databaseName)
                .WithUsername("postgres")
                .WithPassword("postgres");

            var rabbitMqBuilder = new RabbitMqBuilder("rabbitmq:3.13-management")
                .WithEnvironment("RABBITMQ_DEFAULT_VHOST", RabbitMqVirtualHost);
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
                rabbitMqBuilder = rabbitMqBuilder
                    .WithReuse(true)
                    .WithLabel("com.backend-template.test-reuse", "true")
                    .WithLabel("com.backend-template.test-reuse.scope", reuse.Scope)
                    .WithLabel("com.backend-template.test-reuse.project", reuse.Project)
                    .WithLabel("com.backend-template.test-reuse.dependency", "rabbitmq")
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
            RabbitMq = rabbitMqBuilder.Build();
            Redis = redisBuilder.Build();

            await Task.WhenAll(Postgres.StartAsync(), RabbitMq.StartAsync(), Redis.StartAsync());

            if (reuse.Enabled)
            {
                await ResetReusableStateAsync(databaseName);
            }

            PostgresConnectionString = Postgres.GetConnectionString();
            RedisConnectionString = Redis.GetConnectionString();
            var rabbitMqConnectionString = new Uri(RabbitMq.GetConnectionString());
            RabbitMqHostName = rabbitMqConnectionString.Host;
            RabbitMqPort = rabbitMqConnectionString.Port;
        }
        catch (Exception exception) when (exception.GetType().FullName?.Contains("DockerUnavailableException", StringComparison.Ordinal) == true)
        {
            throw new InvalidOperationException(
                "Docker is unavailable. Jobs integration tests require Docker and are never skipped; start Docker and re-run.",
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
        var tasks = new List<Task>(3);

        if (Redis is not null)
        {
            tasks.Add(Redis.DisposeAsync().AsTask());
        }

        if (RabbitMq is not null)
        {
            tasks.Add(RabbitMq.DisposeAsync().AsTask());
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

        var rabbitMqReady = false;
        for (var attempt = 0; attempt < 30; attempt++)
        {
            var checkRunning = await RabbitMq.ExecAsync(["rabbitmq-diagnostics", "--quiet", "check_running"]);
            if (checkRunning.ExitCode == 0)
            {
                rabbitMqReady = true;
                break;
            }

            await Task.Delay(TimeSpan.FromSeconds(1));
        }

        if (!rabbitMqReady)
        {
            throw new InvalidOperationException("Reusable RabbitMQ did not become ready for state reset within 30 seconds.");
        }

        var deleteVirtualHost = await RabbitMq.ExecAsync(["rabbitmqctl", "delete_vhost", RabbitMqVirtualHost]);
        if (deleteVirtualHost.ExitCode != 0)
        {
            throw new InvalidOperationException($"Unable to reset the reusable RabbitMQ virtual host: {deleteVirtualHost.Stderr}");
        }

        var addVirtualHost = await RabbitMq.ExecAsync(["rabbitmqctl", "add_vhost", RabbitMqVirtualHost]);
        var setPermissions = await RabbitMq.ExecAsync(
            ["rabbitmqctl", "set_permissions", "--vhost", RabbitMqVirtualHost, RabbitMqUserName, ".*", ".*", ".*"]);
        if (addVirtualHost.ExitCode != 0 || setPermissions.ExitCode != 0)
        {
            throw new InvalidOperationException($"Unable to recreate the reusable RabbitMQ virtual host: {addVirtualHost.Stderr} {setPermissions.Stderr}");
        }
    }
}
