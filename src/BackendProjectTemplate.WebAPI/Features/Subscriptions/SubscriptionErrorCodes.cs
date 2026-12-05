namespace BackendProjectTemplate.WebAPI.Features.Subscriptions;

/// <summary>Published <c>code</c> values for subscription and subscription plan errors. Never rename or reuse a value.</summary>
public static class SubscriptionErrorCodes
{
    public const string SubscriptionNotFound = "subscription_not_found";
    public const string SubscriptionPlanNotFound = "subscription_plan_not_found";
    public const string SubscriptionPlanCodeConflict = "subscription_plan_code_conflict";
    public const string SubscriptionPlanInactive = "subscription_plan_inactive";
    public const string BillingAccountOwnerNotFound = "billing_account_owner_not_found";
    public const string OwnerTenantMismatch = "owner_tenant_mismatch";
    public const string EntitlementConflict = "subscription_entitlement_conflict";
    public const string IdempotencyKeyReused = "idempotency_key_reused";
    public const string InvalidSubscriptionState = "invalid_subscription_state";
    public const string ConcurrencyConflict = "concurrency_conflict";
    public const string PurchaseFulfillmentNotBlocked = "purchase_fulfillment_not_blocked";
    public const string PurchasePaymentNotSucceeded = "purchase_payment_not_succeeded";
    public const string SubscriptionPurchaseNotFound = "subscription_purchase_not_found";
}
