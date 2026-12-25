-- Run on the schema before HardenFinancialDocumentWorkflows. Rows with a ResolutionIssue require review.
-- Historical evidence may be soft-deleted, but a live non-terminal renewal must resolve to payer records that
-- remain visible to the runtime and must not depend on a deleted attempt/authorization for its current operation.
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
), resolved AS (
    SELECT r."Id" AS "RenewalId", r."Status" AS "RenewalStatus", r."IsDeleted" AS "RenewalIsDeleted",
           (array_agg(e."PaymentId" ORDER BY e.priority, p."CompletedAtUtc" DESC, e."PaymentId")
               FILTER (WHERE e."CanSupplyIdentity"))[1] AS "SourcePaymentId",
           (array_agg(DISTINCT e."StakeholderId"))[1] AS "StakeholderId",
           CASE
               WHEN bool_or(NOT e."ScopeMatches" OR s."Id" IS NULL OR p."TenantId" <> r."TenantId" OR p."CurrencyId" <> r."CurrencyId")
                    FILTER (WHERE e."PaymentId" IS NOT NULL) THEN 'cross_scope_evidence'
               WHEN count(DISTINCT e."StakeholderId") > 1 THEN 'conflicting_payers'
               WHEN NOT coalesce(bool_or(e."CanSupplyIdentity"), false) THEN 'missing_authoritative_payment'
           END AS "EvidenceIssue"
      FROM payments."SubscriptionRenewals" r
      LEFT JOIN evidence e ON e."RenewalId" = r."Id"
      LEFT JOIN payments."PaymentTransactions" p ON p."Id" = e."PaymentId"
      LEFT JOIN stakeholders."Stakeholders" s ON s."Id" = e."StakeholderId" AND s."TenantId" = r."TenantId"
     GROUP BY r."Id"
), checked AS (
    SELECT resolved."RenewalId", resolved."SourcePaymentId", resolved."StakeholderId",
           CASE
               WHEN resolved."EvidenceIssue" IS NOT NULL THEN resolved."EvidenceIssue"
               WHEN NOT resolved."RenewalIsDeleted" AND resolved."RenewalStatus" IN (1, 2, 3, 4, 5)
                    AND source_payment."IsDeleted" THEN 'operational_source_payment_deleted'
               WHEN NOT resolved."RenewalIsDeleted" AND resolved."RenewalStatus" IN (1, 2, 3, 4, 5)
                    AND stakeholder."IsDeleted" THEN 'operational_stakeholder_deleted'
               WHEN NOT resolved."RenewalIsDeleted" AND resolved."RenewalStatus" IN (3, 4, 5)
                    AND EXISTS (
                        SELECT 1
                          FROM payments."SubscriptionRenewalAttempts" attempt
                          LEFT JOIN payments."RecurringPaymentAuthorizations" auth
                            ON auth."Id" = attempt."RecurringAuthorizationId"
                         WHERE attempt."RenewalId" = resolved."RenewalId"
                           AND (attempt."Status" IN (1, 2, 3) OR (
                               resolved."RenewalStatus" = 5 AND attempt."AttemptNumber" = (
                                   SELECT max(latest."AttemptNumber")
                                     FROM payments."SubscriptionRenewalAttempts" latest
                                    WHERE latest."RenewalId" = resolved."RenewalId")))
                           AND (attempt."IsDeleted" OR auth."Id" IS NULL OR auth."IsDeleted"))
                   THEN 'operational_attempt_or_authorization_deleted'
           END AS "ResolutionIssue"
      FROM resolved
      LEFT JOIN payments."PaymentTransactions" source_payment ON source_payment."Id" = resolved."SourcePaymentId"
      LEFT JOIN stakeholders."Stakeholders" stakeholder ON stakeholder."Id" = resolved."StakeholderId"
)
SELECT * FROM checked ORDER BY "RenewalId"
