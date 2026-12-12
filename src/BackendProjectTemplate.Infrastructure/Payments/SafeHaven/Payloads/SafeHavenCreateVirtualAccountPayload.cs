namespace BackendProjectTemplate.Infrastructure.Payments.SafeHaven.Payloads;

internal sealed record SafeHavenCreateVirtualAccountPayload(
    string AccountName,
    int ValidFor,
    SafeHavenSettlementAccountPayload SettlementAccount,
    string AmountControl,
    long Amount,
    string CallbackUrl,
    string ExternalReference);
