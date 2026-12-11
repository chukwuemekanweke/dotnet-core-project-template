namespace BackendProjectTemplate.Domain.Common.Authorization;

public static class PermissionPolicyNames
{
    private const string Prefix = "permission:";
    private const string AnyPrefix = "permission-any:";

    public const string UsersRead = Prefix + ApplicationPermissions.Users.Read;
    public const string UsersManage = Prefix + ApplicationPermissions.Users.Manage;
    public const string UserAnalyticsRead = Prefix + ApplicationPermissions.Users.AnalyticsRead;
    public const string KycRead = Prefix + ApplicationPermissions.Kyc.Read;
    public const string KycManage = Prefix + ApplicationPermissions.Kyc.Manage;
    public const string PaymentsRead = Prefix + ApplicationPermissions.Payments.Read;
    public const string PaymentsManage = Prefix + ApplicationPermissions.Payments.Manage;
    public const string PaymentAnalyticsRead = Prefix + ApplicationPermissions.Payments.AnalyticsRead;
    public const string SubscriptionsRead = Prefix + ApplicationPermissions.Subscriptions.Read;
    public const string SubscriptionAnalyticsRead = Prefix + ApplicationPermissions.Subscriptions.AnalyticsRead;
    public const string SubscriptionsManage = Prefix + ApplicationPermissions.Subscriptions.Manage;
    public const string SubscriptionsAllocate = Prefix + ApplicationPermissions.Subscriptions.Allocate;
    public const string SubscriptionPlansManage = Prefix + ApplicationPermissions.Subscriptions.ManagePlans;
    public const string TenantsRead = Prefix + ApplicationPermissions.Tenants.Read;
    public const string FinancialDocumentsRead = Prefix + ApplicationPermissions.FinancialDocuments.Read;

    /// <summary>
    /// Administrative tenant directory lookup. Satisfied by the dedicated <c>tenants.read</c> permission or,
    /// for existing allocation callers, by <c>subscriptions.allocate</c>. Neither grants the other's rights.
    /// </summary>
    public const string TenantDirectoryRead =
        AnyPrefix + ApplicationPermissions.Tenants.Read + "|" + ApplicationPermissions.Subscriptions.Allocate;

    public const string ProvidersManage = Prefix + ApplicationPermissions.Providers.Manage;
    public const string AuditRead = Prefix + ApplicationPermissions.Audit.Read;
    public const string AuditExport = Prefix + ApplicationPermissions.Audit.Export;

    /// <summary>
    /// Policies satisfied by holding any one of the listed permissions, evaluated in order. Every policy
    /// still requires an authenticated user and an active session.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> AnyPermissionPolicies { get; } =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            [TenantDirectoryRead] = [ApplicationPermissions.Tenants.Read, ApplicationPermissions.Subscriptions.Allocate]
        };

    public static string For(string permission) =>
        ApplicationPermissions.All.Contains(permission)
            ? Prefix + permission
            : throw new ArgumentOutOfRangeException(nameof(permission), permission, "Unknown application permission.");
}
