-- Run on the schema before HardenFinancialDocumentWorkflows. Rows with a ResolutionIssue require review.
WITH evidence AS (
    SELECT r."Id" AS "RenewalId", p."Id" AS "PaymentId", p."StakeholderId",
           p."PaymentStatus" = 3 AND p."PaymentIntent" = 2
               AND p."CompletedAtUtc" <= r."CreatedAtUtc" AS "CanSupplyIdentity", 0 AS priority,
           true AS "ScopeMatches"
      FROM payments."SubscriptionRenewals" r
      JOIN payments."SubscriptionPeriods" period ON period."SubscriptionId" = r."SubscriptionId"
       AND period."PeriodEndUtc" = r."TargetPeriodStartUtc"
      JOIN payments."PaymentTransactions" p ON p."Id" = period."PaymentTransactionId"
    UNION ALL
    SELECT r."Id", p."Id", p."StakeholderId",
           p."PaymentStatus" = 3 AND p."PaymentIntent" = 2 AND p."CompletedAtUtc" <= r."CreatedAtUtc", 1,
           a."BillingAccountId" = r."BillingAccountId" AND a."TenantId" = r."TenantId"
               AND a."CurrencyId" = r."CurrencyId" AND p."PaymentProviderId" = a."PaymentProviderId"
      FROM payments."SubscriptionRenewals" r
      JOIN payments."SubscriptionRenewalAttempts" attempt ON attempt."RenewalId" = r."Id"
      JOIN payments."RecurringPaymentAuthorizations" a ON a."Id" = attempt."RecurringAuthorizationId"
      JOIN payments."PaymentTransactions" p ON p."Id" = a."SourcePaymentTransactionId"
    UNION ALL
    SELECT attempt."RenewalId", p."Id", p."StakeholderId",
           p."PaymentIntent" = 2 AND p."PaymentStatus" = 3 AND p."CompletedAtUtc" IS NOT NULL,
           2, p."PaymentIntent" = 2
      FROM payments."SubscriptionRenewalAttempts" attempt
      JOIN payments."PaymentTransactions" p ON p."Id" = attempt."PaymentTransactionId"
), checked AS (
    SELECT r."Id" AS "RenewalId",
           (array_agg(e."PaymentId" ORDER BY e.priority, p."CompletedAtUtc" DESC, e."PaymentId")
               FILTER (WHERE e."CanSupplyIdentity"))[1] AS "SourcePaymentId",
           (array_agg(DISTINCT e."StakeholderId"))[1] AS "StakeholderId",
           CASE
               WHEN bool_or(NOT e."ScopeMatches" OR s."Id" IS NULL OR p."TenantId" <> r."TenantId" OR p."CurrencyId" <> r."CurrencyId")
                    FILTER (WHERE e."PaymentId" IS NOT NULL) THEN 'cross_scope_evidence'
               WHEN count(DISTINCT e."StakeholderId") > 1 THEN 'conflicting_payers'
               WHEN NOT coalesce(bool_or(e."CanSupplyIdentity"), false) THEN 'missing_authoritative_payment'
           END AS "ResolutionIssue"
      FROM payments."SubscriptionRenewals" r
      LEFT JOIN evidence e ON e."RenewalId" = r."Id"
      LEFT JOIN payments."PaymentTransactions" p ON p."Id" = e."PaymentId"
      LEFT JOIN stakeholders."Stakeholders" s ON s."Id" = e."StakeholderId" AND s."TenantId" = r."TenantId"
     GROUP BY r."Id"
)
SELECT * FROM checked ORDER BY "RenewalId"
