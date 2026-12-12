namespace BackendProjectTemplate.DatabaseMigrator.IntegrationTests.Infrastructure;

/// <summary>
/// Minimal tenant, billing account, stakeholder and subscription rows for upgrade tests that insert legacy purchases or
/// renewals. Migrations that rewrite those tables (a column type change) make PostgreSQL re-check their foreign keys
/// on the next update in the same transaction, so legacy rows need real parents, as production rows always have.
/// Run inside <c>session_replication_role = replica</c>; the parents' own references are not checked.
/// </summary>
public static class SubscriptionParentRows
{
    public const string TenantId = "019a9c00-0000-7000-8000-0000000000d1";
    public const string BillingAccountId = "019a9c00-0000-7000-8000-0000000000d2";
    public const string StakeholderId = "019a9c00-0000-7000-8000-0000000000d3";
    public const string SubscriptionId = "019a9c00-0000-7000-8000-0000000000d4";

    public const string BasicPlanIdSql = """(SELECT "Id" FROM payments."SubscriptionPlans" WHERE "Code" = 'BASIC')""";

    public const string InsertSql = $"""
        INSERT INTO stakeholders."Tenants" ("Id", "BrandKey", "CreatedAtUtc", "IsDeleted", "Name", "UpdatedAtUtc")
        VALUES ('{TenantId}', 'legacy-upgrade-tenant', NOW(), FALSE, 'Legacy Tenant', NOW());
        INSERT INTO stakeholders."Stakeholders" (
            "Id", "AppUserId", "CountryId", "CreatedAtUtc", "FirstName", "IsDeleted", "IsVerified", "Language",
            "LastName", "StakeholderTypeId", "TenantId", "Theme", "UpdatedAtUtc")
        VALUES ('{StakeholderId}', gen_random_uuid(), gen_random_uuid(), NOW(), 'Legacy', FALSE, TRUE, 'en',
                'Owner', gen_random_uuid(), '{TenantId}', 'system', NOW());
        INSERT INTO payments."BillingAccounts" (
            "Id", "CreatedAtUtc", "DisplayName", "IsDeleted", "OwnerType", "StakeholderId", "TenantId", "UpdatedAtUtc")
        VALUES ('{BillingAccountId}', NOW(), 'Legacy Owner', FALSE, 2, '{StakeholderId}', '{TenantId}', NOW());
        INSERT INTO payments."Subscriptions" (
            "Id", "AutoRenew", "BillingAccountId", "BillingInterval", "CancelAtPeriodEnd", "CreatedAtUtc", "IsDeleted",
            "PlanId", "Status", "TenantId", "UpdatedAtUtc")
        VALUES ('{SubscriptionId}', TRUE, '{BillingAccountId}', 1, FALSE, NOW(), FALSE, {BasicPlanIdSql}, 1,
                '{TenantId}', NOW());
        """;
}
