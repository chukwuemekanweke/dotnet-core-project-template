# Observability

With local infrastructure, start the monitoring services from the repository root.

```sh
docker compose -f docker-compose.yml -f docker-compose.local.yml --profile local up -d grafana otel-collector
```

Open [Grafana](http://localhost:3000). Provisioning loads dashboards from [the dashboard directory](../../observability/grafana/dashboards) and connects the four data sources. Start the [application hosts](../local-development.md) and send traffic before interpreting blank panels.

| Signal | Local path | First check |
| --- | --- | --- |
| HTTP metrics | Prometheus scrapes WebAPI and Consumer | [Targets](http://localhost:9090/targets) and [WebAPI metrics](http://localhost:8080/metrics) |
| Structured logs | OTLP collector to Loki | Explore by service and expand event metadata |
| Traces | Collector tail sampling to Tempo | Search a retained trace ID and check [sampling rules](tail-sampling.md) |
| CPU profiles | Linux containers to Pyroscope | Select the application in Profiles Drilldown |

Compose scrape targets use service names on the Docker network. An SDK host on localhost is outside that network. In managed mode configure the Grafana Cloud OTLP gateway and profiling settings separately. See [authentication events](authentication-events.md) and [payment events](payment-events.md).

## Profiling

The container images support continuous profiling in both modes.

- In cloud mode, the `webapi`, `consumer`, and `jobs` containers push profiles to `PYROSCOPE_SERVER_ADDRESS` using the configured basic-auth credentials.
- In local mode, Grafana provisions a `Pyroscope` data source automatically and the containers push profiles to `http://pyroscope:4040`.
- The current profiling setup is container-only. Grafana's .NET profiler currently supports Linux on `amd64`, so `dotnet run` on Windows/macOS is not profiled by this configuration.

Open Grafana Cloud, or local Grafana at `http://localhost:3000` when the `local` profile is enabled, and use Profiles Drilldown or Explore to inspect:

- `backendprojecttemplate.webapi`
- `backendprojecttemplate.consumer`
- `backendprojecttemplate.jobs`

[Documentation index](../../README.md#documentation)
