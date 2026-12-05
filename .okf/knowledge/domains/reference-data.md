---
type: domain
title: Reference Data Domain
description: Countries, currencies, and languages reference data
resource: okf://knowledge/domains/reference-data
tags:
    - context
    - domain
    - reference-data
governance: context
code_refs:
    - src/BackendProjectTemplate.Application/ReferenceData/**
    - src/BackendProjectTemplate.Domain/ReferenceData/**
    - src/BackendProjectTemplate.WebAPI/Features/ReferenceData/**
    - src/BackendProjectTemplate.Domain/Payments/Entities/Currency.cs
    - src/BackendProjectTemplate.Domain/Common/Formatting/CurrencyMinorUnits.cs
    - tests/unit/BackendProjectTemplate.WebAPI.UnitTests/Features/ReferenceData/**
    - tests/unit/BackendProjectTemplate.Application.UnitTests/ReferenceData/**
    - tests/integration/BackendProjectTemplate.WebAPI.IntegrationTests/ReferenceData/**
sources:
    - kind: file
      path: src/BackendProjectTemplate.Domain/ReferenceData/Entities/Country.cs
generated:
    at: "2026-09-23T00:00:00Z"
    by: human
status: stable
---
## Scope

Read-mostly reference data: `Country`/`Currency`/`CountryCurrency` (payments/stakeholder-facing) and `Language` (stakeholder preferences, see [[stakeholders]]). Exposed via
`GetCountries`/`GetCurrencies`/`GetLanguages` features under `api/v1/reference-data/*` and seeded through
`DatabaseMigrator` post-deploy scripts rather than created via API. Query paths use the specification pattern described in [[persistence]]
(`ReferenceData/Specifications`).

## Currency directory

`GET /api/v1/reference-data/currencies` (`GetCurrencies`) returns every recognized `Currency` row (the
`payments.Currencies` catalog), active or deactivated, ordered by code then id, through `IReadRepository` and
`RecognizedCurrenciesSpecification`. It requires `RequireActiveSession` (not anonymous like countries, no admin
permission) and is not cached so `IsActive` never goes stale. Rules:

- Recognized is not enabled: `isActive` is only the catalog flag and is never payment eligibility (that also
  needs `CountryCurrency` and provider configurations, which the directory must not expose).
- `minorUnitExponent` comes only from `Domain.Common.Formatting.CurrencyMinorUnits`; unknown codes are `null`,
  never a guessed `2`. Do not add a second exponent mapping; add new codes to `CurrencyMinorUnits`.
- Historical currencies stay resolvable because currencies are deactivated, never hard-deleted; soft-deleted
  rows are omitted by the global filter.

Follows the standard [[vertical-slices]] feature-folder shape and the [[unit-testing]]/[[integration-testing]] conventions.
