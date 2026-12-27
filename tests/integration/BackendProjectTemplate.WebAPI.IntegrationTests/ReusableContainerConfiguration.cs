namespace BackendProjectTemplate.WebAPI.IntegrationTests;

internal sealed class ReusableContainerConfiguration
{
    private const string ReuseVariable = "BACKEND_TEMPLATE_TESTCONTAINERS_REUSE";
    private const string ScopeVariable = "BACKEND_TEMPLATE_TESTCONTAINERS_SCOPE";
    private const string SessionVariable = "BACKEND_TEMPLATE_TESTCONTAINERS_SESSION";

    private ReusableContainerConfiguration(bool enabled, string scope)
    {
        Enabled = enabled;
        Scope = scope;
    }

    public bool Enabled { get; }
    public string Scope { get; }
    public string Project => "webapi";
    public string Version => "1";

    public static ReusableContainerConfiguration Create()
    {
        var requested = string.Equals(
            Environment.GetEnvironmentVariable(ReuseVariable),
            "true",
            StringComparison.OrdinalIgnoreCase);
        var isCi = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CI")) ||
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));

        if (!requested || isCi)
        {
            return new ReusableContainerConfiguration(false, string.Empty);
        }

        var scope = Environment.GetEnvironmentVariable(ScopeVariable);
        var session = Environment.GetEnvironmentVariable(SessionVariable);
        if (string.IsNullOrWhiteSpace(scope) || string.IsNullOrWhiteSpace(session))
        {
            throw new InvalidOperationException(
                "Reusable Testcontainers must be started through scripts/test-local.ps1 so locking and dirty-state protection are active.");
        }

        return new ReusableContainerConfiguration(true, scope);
    }
}
