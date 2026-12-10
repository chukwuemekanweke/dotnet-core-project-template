using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using BackendProjectTemplate.Infrastructure.Persistence;
using BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments;

[Collection(nameof(ContainersCollection))]
public sealed class When_PersistingFinancialDocuments_Should(ContainersFixture fixture) : IAsyncLifetime
{
    private readonly Guid _tenantId = Guid.CreateVersion7();
    private readonly string _brandKey = $"financial-docs-{Guid.NewGuid():N}";
    private CustomWebApplicationFactory _factory = default!;
    private HttpClient _client = default!;
    private Guid _billingAccountId;
    private Guid _currencyId;
    private Guid _paymentId;
    private Guid _invoiceId;
    private Guid _receiptId;

    [Fact]
    public async Task RoundTripSnapshotsAndRejectTrackedIssuedMutation()
    {
        await SeedReferencesAsync();
        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var allocator = scope.ServiceProvider.GetRequiredService<IFinancialDocumentNumberAllocator>();
            await using var transaction = await dbContext.Database.BeginTransactionAsync();
            var issuedAt = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
            var issuer = DocumentPartySnapshot.Create("Example Issuer Ltd", "NG", taxIdentifier: "TAX-ISSUER");
            var recipient = DocumentPartySnapshot.Create("Example Recipient", "NG", email: "billing@example.test");
            var invoice = Invoice.CreateDraft(
                _tenantId, _billingAccountId, BillingAccountOwnerType.Tenant, _currencyId, "NGN", 2,
                FinancialDocumentSourceType.ExternalBusinessOperation,
                externalSourceId: Guid.CreateVersion7().ToString("N"));
            invoice.SetParties(issuer, recipient);
            invoice.AddLine("Persisted service", 2.5m, 4.00m, 0, TaxSnapshot.NoTax());
            invoice.Issue("2026", await allocator.AllocateAsync(_tenantId, FinancialDocumentType.Invoice, "2026"), issuedAt, issuedAt.AddDays(7));
            var payment = await dbContext.PaymentTransactions.SingleAsync(item => item.Id == _paymentId);
            var evidence = VerifiedSettlementEvidence.FromSucceededPayment(payment, 2);
            invoice.RecordFullSettlement(evidence);
            var receipt = Receipt.IssueFromVerifiedPayment(
                _tenantId, _billingAccountId, BillingAccountOwnerType.Tenant, "2026",
                await allocator.AllocateAsync(_tenantId, FinancialDocumentType.Receipt, "2026"), issuedAt.AddMinutes(1),
                evidence, "NGN", 2, issuer, recipient, "invoice_settlement", invoice.Id, "Invoice settlement");
            _invoiceId = invoice.Id;
            _receiptId = receipt.Id;
            dbContext.Invoices.Add(invoice);
            dbContext.Receipts.Add(receipt);
            await dbContext.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var invoice = await dbContext.Invoices.AsNoTracking().Include("_lines").SingleAsync(item => item.Id == _invoiceId);
            var receipt = await dbContext.Receipts.AsNoTracking().SingleAsync(item => item.Id == _receiptId);
            invoice.PublicNumber.ShouldBe("INV-2026-000001");
            invoice.Status.ShouldBe(InvoiceStatus.Paid);
            invoice.GrandTotal.ShouldBe(10.00m);
            invoice.Issuer!.TaxIdentifier.ShouldBe("TAX-ISSUER");
            invoice.Recipient!.Email.ShouldBe("billing@example.test");
            invoice.Lines.ShouldHaveSingleItem().Quantity.ShouldBe(2.5m);
            receipt.PublicNumber.ShouldBe("RCT-2026-000001");
            receipt.AmountReceived.ShouldBe(10.00m);
            receipt.Description.ShouldBe("Invoice settlement");
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var invoice = await dbContext.Invoices.SingleAsync(item => item.Id == _invoiceId);
            dbContext.Entry(invoice).Property(item => item.GrandTotal).CurrentValue = 9.99m;
            await Should.ThrowAsync<FinancialDocumentImmutabilityException>(() => dbContext.SaveChangesAsync());
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var invoice = await dbContext.Invoices.SingleAsync(item => item.Id == _invoiceId);
            dbContext.Entry(invoice.Issuer!).Property(item => item.Name).CurrentValue = "Changed issuer";
            await Should.ThrowAsync<FinancialDocumentImmutabilityException>(() => dbContext.SaveChangesAsync());
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var line = await dbContext.InvoiceLines.SingleAsync(item => item.InvoiceId == _invoiceId);
            dbContext.Entry(line).Property(item => item.Description).CurrentValue = "Changed line";
            await Should.ThrowAsync<FinancialDocumentImmutabilityException>(() => dbContext.SaveChangesAsync());
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var line = await dbContext.InvoiceLines.SingleAsync(item => item.InvoiceId == _invoiceId);
            dbContext.Entry(line.Tax).Property(item => item.Code).CurrentValue = "CHANGED_TAX";
            await Should.ThrowAsync<FinancialDocumentImmutabilityException>(() => dbContext.SaveChangesAsync());
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var invoice = await dbContext.Invoices.SingleAsync(item => item.Id == _invoiceId);
            dbContext.Entry(invoice).Property(item => item.Status).CurrentValue = InvoiceStatus.Overdue;
            await Should.ThrowAsync<FinancialDocumentImmutabilityException>(() => dbContext.SaveChangesAsync());
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var receipt = await dbContext.Receipts.SingleAsync(item => item.Id == _receiptId);
            dbContext.Receipts.Remove(receipt);
            await Should.ThrowAsync<FinancialDocumentImmutabilityException>(() => dbContext.SaveChangesAsync());
        }
    }

    public Task InitializeAsync()
    {
        _factory = new CustomWebApplicationFactory(fixture.PostgresConnectionString, fixture.RedisConnectionString);
        _client = _factory.CreateClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await dbContext.Receipts.IgnoreQueryFilters().Where(item => item.Id == _receiptId).ExecuteDeleteAsync();
            await dbContext.InvoiceLines.IgnoreQueryFilters().Where(item => item.InvoiceId == _invoiceId).ExecuteDeleteAsync();
            await dbContext.Invoices.IgnoreQueryFilters().Where(item => item.Id == _invoiceId).ExecuteDeleteAsync();
            await dbContext.FinancialDocumentNumberSequences.Where(item => item.TenantId == _tenantId).ExecuteDeleteAsync();
            await dbContext.PaymentTransactions.IgnoreQueryFilters().Where(item => item.Id == _paymentId).ExecuteDeleteAsync();
            await dbContext.BillingAccounts.IgnoreQueryFilters().Where(item => item.Id == _billingAccountId).ExecuteDeleteAsync();
            await dbContext.Currencies.IgnoreQueryFilters().Where(item => item.Id == _currencyId).ExecuteDeleteAsync();
            await dbContext.Tenants.IgnoreQueryFilters().Where(item => item.Id == _tenantId).ExecuteDeleteAsync();
        }
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task SeedReferencesAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenant = Tenant.Create(_tenantId, "Financial Documents Test", _brandKey);
        var account = BillingAccount.Create(_tenantId, BillingAccountOwnerType.Tenant, null, "Financial Documents Test");
        var currency = Currency.Create("NGN", "Naira", true);
        var payment = PaymentTransaction.Create(
            Guid.CreateVersion7().ToString("N"), PaymentIntent.WalletTopUp, Guid.CreateVersion7(), 1000,
            currency.Id, Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), _tenantId);
        payment.MarkInitiated("verified-provider-reference", null, DateTimeOffset.UtcNow.AddHours(1), null);
        payment.MarkSucceeded(payment.ProviderReference, "verified", DateTimeOffset.UtcNow);
        _billingAccountId = account.Id;
        _currencyId = currency.Id;
        _paymentId = payment.Id;
        dbContext.AddRange(tenant, account, currency, payment);
        await dbContext.SaveChangesAsync();
    }
}
