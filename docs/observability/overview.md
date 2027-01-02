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

## Cloud dashboard acceptance

[Enable dashboard sync](../ci-cd.md#grafana-cloud-dashboards) separately from OTLP ingestion. Local Compose needs no Cloud settings. Add or edit classic dashboard JSON under the existing dashboards directory. Give new files a unique stable UID, title, panels and explicit local data source UIDs. Keep the UID when editing. Declare new source types and any new label mappings in the dashboard config and update both Environment targets. Use relative links and test the PR check.

Before production, verify the following on an approved test stack.

1. Sync twice and check one folder, unchanged versions and scoped links. Deploy one panel edit and verify only that dashboard changes. Check Explore and payment navigation against a second environment.
2. Compare HTTP server and client duration count and bucket series in Explore, including job, http_route, http_response_status_code and server_address. [Cloud OTLP mapping](https://grafana.com/docs/grafana-cloud/send-data/otlp/otlp-format-considerations/) can prefix job with the service namespace. Use actual job values and provider hosts. Missing buckets, changed metric names or different labels require a compatibility review.
3. Check Loki service_name against WebAPI, Consumer and Jobs. Inspect a known event body and structured metadata. Confirm that the JSON parser yields custom_event_name, provider, currency_code, payment_intent and terminal_state without parser errors. A metadata-only pipeline may need different queries. Keep sync disabled until compatible. Test each payment filter, compare a known success and failure, then open a Tempo trace. These are operational views. Use persisted records for accounting.
4. Check a denied write and manual retry without rollout. Verify no other project's or environment's signals are visible through any configured source.
