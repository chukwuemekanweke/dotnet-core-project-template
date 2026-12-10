using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Entities;

namespace BackendProjectTemplate.Application.UnitTests.FinancialDocuments;

internal static class FinancialDocumentTestData
{
    public const decimal PlanPriceMinorUnits = 1_250_000m;
    public const decimal PlanPriceMajorUnits = 12_500.00m;
    public static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    public static Currency Naira() => Currency.Create("NGN", "Naira", true);

    public static FinancialDocumentCurrency Snapshot(Currency currency) => FinancialDocumentCurrency.FromReferenceData(currency);

    public static BillingAccount TenantAccount(Guid tenantId) =>
        BillingAccount.Create(tenantId, BillingAccountOwnerType.Tenant, null, "Tenant account");

    public static BillingAccount StakeholderAccount(Guid tenantId, Guid stakeholderId) =>
        BillingAccount.Create(tenantId, BillingAccountOwnerType.Stakeholder, stakeholderId, "Customer account");

    public static SubscriptionPlan Plan(Currency currency, decimal priceMinorUnits = PlanPriceMinorUnits) =>
        SubscriptionPlan.Create($"FD_{Guid.CreateVersion7():N}"[..20], "Plan", priceMinorUnits, currency.Id, BillingInterval.Monthly, true);

    public static (SubscriptionPurchase Purchase, PaymentTransaction Payment) Purchase(
        BillingAccount account,
        SubscriptionPlan plan,
        Guid stakeholderId,
        bool succeeded = true)
    {
        var payment = PaymentTransaction.Create(
            Guid.CreateVersion7().ToString("N"),
            PaymentIntent.Subscription,
            Guid.CreateVersion7(),
            plan.GetPrice(BillingInterval.Monthly),
            plan.CurrencyId,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            stakeholderId,
            account.TenantId);
        var purchase = SubscriptionPurchase.Create(
            account.TenantId,
            account.Id,
            Guid.CreateVersion7(),
            plan,
            BillingInterval.Monthly,
            payment.Id,
            stakeholderId);
        if (succeeded)
        {
            Succeed(payment, Now.AddMinutes(-5));
        }

        return (purchase, payment);
    }

    public static PaymentTransaction WalletTopUp(
        Guid tenantId,
        Guid stakeholderId,
        Guid currencyId,
        decimal amountMinorUnits = 5_000m,
        bool succeeded = true)
    {
        var payment = PaymentTransaction.Create(
            Guid.CreateVersion7().ToString("N"),
            PaymentIntent.WalletTopUp,
            Guid.CreateVersion7(),
            amountMinorUnits,
            currencyId,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            stakeholderId,
            tenantId);
        if (succeeded)
        {
            Succeed(payment, Now.AddMinutes(-5));
        }

        return payment;
    }

    public static void Succeed(PaymentTransaction payment, DateTimeOffset completedAtUtc)
    {
        payment.MarkInitiated($"provider-{payment.Id:N}", null, completedAtUtc.AddHours(1), null);
        payment.MarkSucceeded(payment.ProviderReference, "verified", completedAtUtc);
    }

    public static DocumentPartySnapshot Party(string name = "Party") => DocumentPartySnapshot.Create(name, "NG");

    public static InvoiceSourceAttribution External(BillingAccount account) =>
        InvoiceSourceAttribution.ForExternalBusinessOperation(account, Guid.CreateVersion7().ToString("N"));

    public static Invoice ReadyDraft(InvoiceSourceAttribution source, Currency currency, decimal unitAmount = PlanPriceMajorUnits)
    {
        var invoice = Invoice.CreateDraft(source, Snapshot(currency));
        invoice.SetParties(Party("Issuer"), Party("Recipient"));
        invoice.AddLine("Subscription", 1, unitAmount, 0, TaxSnapshot.NoTax());
        return invoice;
    }

    public static Invoice IssuedSubscriptionInvoice(
        BillingAccount account,
        SubscriptionPurchase purchase,
        PaymentTransaction payment,
        Currency currency)
    {
        var source = InvoiceSourceAttribution.ForSubscriptionPurchase(account, purchase, payment, Snapshot(currency));
        var invoice = ReadyDraft(source, currency);
        invoice.Issue(source, Snapshot(currency), "2026", 1, Now, Now.AddDays(7));
        return invoice;
    }
}
