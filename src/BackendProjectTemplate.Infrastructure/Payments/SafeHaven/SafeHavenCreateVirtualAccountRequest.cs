namespace BackendProjectTemplate.Infrastructure.Payments.SafeHaven;

/// <param name="Amount">
/// The provider-facing amount in whole lowest currency units, exactly as this integration has always sent it. SafeHaven
/// documents the field as an integer without stating its unit, so the platform's actual amount is converted to lowest
/// units inside the adapter to keep the external request unchanged.
/// </param>
public sealed record SafeHavenCreateVirtualAccountRequest(
    string ExternalReference,
    string AccountName,
    long Amount);
