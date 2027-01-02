# Local development

Run commands from the solution root. Use a clean checkout, Git, .NET 10 and Docker Compose v2. Docker builds mount GitHub Packages credentials as build secrets. Set `GITHUB_USERNAME` and `GITHUB_PAT` with package read access in a private shell or the ignored Compose `.env`. See [.env.example](../.env.example) and [package sources](../nuget.config). A host SDK restore reads the shell environment, not Compose's file.

## Choose a mode

| Goal | Services |
| --- | --- |
| HTTP development | PostgreSQL, migrations, Redis and WebAPI |
| Deliver messages or run scheduled work | Add RabbitMQ, Jobs and Consumer |
| Inspect logs, traces and dashboards | Add Grafana, collector, Loki, Tempo, Prometheus and Pyroscope |
| Test provider features | Configure only the relevant sandbox, storage or mail settings |

The default [Compose file](../docker-compose.yml) expects managed infrastructure. The [local override](../docker-compose.local.yml) redirects hosts to containers. Include **both files and the local profile** for local infrastructure. Selecting a service includes its dependencies. Omit service names to start the whole stack.

## Run with the SDK

Expose just the data services. The development hosts use localhost with PostgreSQL on 5433 and Redis on 6379. Configure the package feed in your shell first.

```sh
docker compose -f docker-compose.yml -f docker-compose.local.yml --profile local up -d --wait postgres redis
dotnet restore
dotnet build --no-restore -m:2
dotnet run --no-build --project src/BackendProjectTemplate.DatabaseMigrator
dotnet run --no-build --project src/BackendProjectTemplate.WebAPI --launch-profile http
```

Wait for exit code 0 from the migrator before starting the API. View [Scalar](http://localhost:5000/scalar) and [OpenAPI](http://localhost:5000/openapi/v1.json). Start RabbitMQ for SDK workers, then run each host in its own terminal.

```sh
docker compose -f docker-compose.yml -f docker-compose.local.yml --profile local up -d --wait rabbitmq
dotnet run --no-build --project src/BackendProjectTemplate.Jobs
dotnet run --no-build --project src/BackendProjectTemplate.Consumer
```

## Running workers

For containerized development, use the [API quick start](../README.md#quick-start) and add the two workers. Compose waits for successful migration. To run only the migrator, use the second command independently.

```sh
docker compose -f docker-compose.yml -f docker-compose.local.yml --profile local up -d --build jobs consumer
docker compose -f docker-compose.yml -f docker-compose.local.yml --profile local run --rm --build database-migrator
```

The broker uses port 5672. Open [RabbitMQ Management](http://localhost:15672) for queues. Consumer and Jobs expose `/health/readiness` and `/health/liveness` on host ports 8082 and 8083 respectively. For the complete stack run the following.

```sh
docker compose -f docker-compose.yml -f docker-compose.local.yml --profile local up -d --build
```

To stop this stack and retain named volumes, use `docker compose -f docker-compose.yml -f docker-compose.local.yml --profile local down`.

## Configuration and managed services

Host defaults load appsettings.json, then the environment-specific file. Environment variables override JSON. Use double underscores for nested keys such as `ConnectionStrings__PostgresWrite`, `ConnectionStrings__PostgresRead`, `ConnectionStrings__Redis`, `Messaging__RabbitMq__HostName` and `OpenTelemetry__OtlpEndpoint`. Check launch profiles for development overrides. Command-line settings take precedence in normal SDK runs. Production has a separate [file-based contract](architecture/production-configuration.md).

For cloud development, populate the example file's database URLs, Redis, RabbitMQ and telemetry settings, then run `docker compose up -d --build`. Use a development database because startup runs migrations. Neon, Redis Cloud, CloudAMQP and Grafana Cloud are examples. Configure Google, Mailtrap, R2, KYCAID and payment providers only for the features under test. Never commit local credentials or copy them into a generated project.

For a helper-based setup, copy one example **once** and edit the ignored copy before running it. Both default to Cloud and support Local. They recreate services.

```powershell
Copy-Item docker-compose.env.example.ps1 docker-compose.local.ps1
# Configure the private copy before continuing.
.\docker-compose.local.ps1 -InfrastructureMode Local
```

```bash
cp docker-compose.env.example.sh docker-compose.local.sh
# Configure the private copy before continuing.
bash docker-compose.local.sh Local
```

## Troubleshooting

| Symptom | Check |
| --- | --- |
| Restore fails with 401 or NU1301 | Confirm package read access and the credential source used by the SDK or Compose. Avoid printing environment variables. |
| API container does not start | Inspect `docker compose -f docker-compose.yml -f docker-compose.local.yml --profile local ps -a` and the database-migrator logs. Follow [migration recovery](architecture/database-migrations.md#failure-recovery). |
| Cannot reach local infrastructure | Verify both Compose files, the local profile and free host ports. Use container service names inside Compose and localhost from SDK hosts. |
| API returns 400 with `tenant_header_required` | Set `X-Tenant-Id` to the development tenant UUID. Protected routes still require authentication. For membership-restricted routes, the tenant must match the signed-in stakeholder. |
| Confirmation without business completion | Check Jobs readiness, broker queues, Consumer readiness and [payment events](observability/payment-events.md). |
| Dashboard empty | Check the [observability pipeline](observability/overview.md) and the time range. API-only mode omits the collector. |
| Tests fail before a scenario starts | Run `docker info`, check available memory and image access, then rerun the affected [test project](testing.md). |

[Documentation index](../README.md#documentation)
