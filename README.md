# Backend Project Template

Build a multi-tenant .NET 10 API with identity, billing and asynchronous workers. This template suits subscription products, customer portals and administrative backends. Domain rules live in aggregates, application use cases in feature folders, and external integrations in Infrastructure.

[Quick start](#quick-start) ? [Generate a project](#generate-a-project) ? [Documentation](#documentation)

## Stack and capabilities

- **Core** ? ASP.NET Core, Identity and EF Core 10, PostgreSQL via Npgsql, Redis for distributed state and RabbitMQ for background delivery. See [package versions](Directory.Packages.props).
- **Accounts** ? stakeholder profiles, tenant context, JWT sessions, passkeys, MFA, roles, administrative permissions and audit history.
- **Billing** ? wallet funding, subscriptions, renewals, invoices, receipts and payment reconciliation. Configure providers for the flows you use.
- **Operations** ? transactional outbox, scheduled jobs, private exports, one-shot migrations, xUnit and Testcontainers. GitHub Actions delegates CI and deployment to the shared toolkit.
- **Optional integrations** ? Google sign-in, KYCAID, Mailtrap, Cloudflare R2, Bachs, Credo, SafeHaven and the local OpenTelemetry/Grafana stack.

## Quick start

Install Git, the .NET 10 SDK and Docker with Compose v2 and Linux containers. You need read access to the GitHub Packages feed in [nuget.config](nuget.config). For generation, start with a fresh standalone clone before configuring local credentials.

```sh
git clone https://github.com/chukwuemekanweke/dotnet-core-project-template.git
cd dotnet-core-project-template
cp .env.example .env
```

In PowerShell use `Copy-Item .env.example .env`. Set `GITHUB_USERNAME` and `GITHUB_PAT` in the ignored file for private package restore. Keep optional integrations disabled unless configured. For a local API with its dependencies and migration step, run the following from the repository root.

```sh
docker compose -f docker-compose.yml -f docker-compose.local.yml --profile local up -d --build webapi
docker compose -f docker-compose.yml -f docker-compose.local.yml --profile local ps -a
```

Check [health](http://localhost:8080/health), then open [Scalar](http://localhost:8080/scalar) or the [OpenAPI document](http://localhost:8080/openapi/v1.json). For email, fulfillment and exports, start [Jobs and Consumer](docs/local-development.md#running-workers). For SDK builds, managed services or monitoring, see [local development](docs/local-development.md).

## Generate a project

From a fresh standalone template clone, install and generate into a sibling directory.

```sh
dotnet new install .
dotnet new backend-template --organizationAbbreviation CN --clientName Acme --clientProjectName Ordering -o ../CN.Acme.Ordering
```

The root name is `CN.Acme.Ordering`. The [generation guide](docs/project-generation.md) covers parameters, PowerShell and Bash helpers, and what changes in generated projects.

## Architecture

Arrows show direct project references. WebAPI handles requests, Jobs dispatches scheduled work, Consumer processes messages and DatabaseMigrator runs before rollout. Infrastructure implements persistence and integrations. Application coordinates use cases, Domain enforces invariants and Contracts shares message types.

```mermaid
flowchart LR
    WebAPI --> Application
    WebAPI --> Infrastructure
    Jobs --> Application
    Jobs --> Domain
    Jobs --> Infrastructure
    Consumer --> Infrastructure
    Consumer --> Domain
    Consumer --> Contracts
    DatabaseMigrator --> Infrastructure
    Infrastructure --> Application
    Infrastructure --> Domain
    Application --> Domain
    Application --> Contracts
    Domain --> Contracts
```

## Documentation

1. **Start here** ? [Local development and configuration](docs/local-development.md) ? [Project generation](docs/project-generation.md) ? [Troubleshooting](docs/local-development.md#troubleshooting)
2. **Design** ? [Solution structure, handlers and caching](docs/architecture/application.md) ? [Messaging, outbox and jobs](docs/architecture/messaging.md) ? [Database migrations](docs/architecture/database-migrations.md) ? [API errors](docs/architecture/api-error-contract.md)
3. **Identity** ? [Authentication](docs/architecture/authentication.md) ? [Authorization](docs/architecture/authorization.md) ? [KYCAID](docs/kycaid-kyc.md) ? [Customer KYC and billing](docs/architecture/customer-kyc-and-billing-integration.md)
4. **Payments** ? [Checkout and fulfillment](docs/architecture/payments.md) ? [Bachs](docs/integrations/bachs-payments.md) ? [Subscription API](docs/architecture/subscription-billing-api.md) ? [Financial documents](docs/architecture/financial-documents.md) ? [Invoice and receipt API](docs/architecture/financial-documents-api.md)
5. **Files and notifications** ? [Avatar uploads and storage](docs/storage.md) ? [Asynchronous exports](docs/architecture/asynchronous-exports.md) ? [Email rendering](docs/notifications/email-rendering.md) ? [Notification audit and plan](docs/notifications/be-notif-audit.md)
6. **Administration** ? [Audit history](docs/architecture/administrative-audit.md) ? [Tenant directory](docs/architecture/admin-tenant-directory-api.md) ? [Currency directory](docs/architecture/currency-directory-api.md) ? [User activity](docs/architecture/user-activity.md)
7. **Analytics** ? [Dashboard requirements](docs/architecture/admin-dashboard-data-requirements.md) ? [Users](docs/architecture/administrative-user-analytics.md) ? [Payments](docs/architecture/payment-analytics.md) ? [Subscriptions](docs/architecture/subscription-analytics.md)
8. **Observability** ? [Local stack and profiling](docs/observability/overview.md) ? [Trace sampling](docs/observability/tail-sampling.md) ? [Authentication events](docs/observability/authentication-events.md) ? [Payment events](docs/observability/payment-events.md)
9. **Delivery** ? [Testing](docs/testing.md) ? [Template Git workflow](docs/git-workflow.md) ? [CI/CD and deployment](docs/ci-cd.md) ? [Production configuration](docs/architecture/production-configuration.md)
