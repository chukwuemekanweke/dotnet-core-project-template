using BackendProjectTemplate.Application.FinancialDocuments.Features.IssueInvoice;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Payments;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace BackendProjectTemplate.Application.UnitTests.FinancialDocuments.IssueInvoice;

public sealed class When_IssuingInvoice_WithValidDraft_Should
{
    [Fact]
    public async Task AllocateAndCommitNumberAtomically()
    {
        var tenantId = Guid.CreateVersion7();
        var now = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
        var invoice = Invoice.CreateDraft(
            tenantId, Guid.CreateVersion7(), BillingAccountOwnerType.Tenant, Guid.CreateVersion7(), "NGN", 2,
            FinancialDocumentSourceType.ExternalBusinessOperation,
            externalSourceId: Guid.CreateVersion7().ToString("N"));
        invoice.SetParties(DocumentPartySnapshot.Create("Issuer", "NG"), DocumentPartySnapshot.Create("Recipient", "NG"));
        invoice.AddLine("Service", 1, 1000, 0, TaxSnapshot.NoTax());
        var repository = Substitute.For<IRepository<Invoice>>();
        repository.FirstOrDefaultAsync(Arg.Any<ISpecification<Invoice>>(), Arg.Any<CancellationToken>()).Returns(invoice);
        var allocator = Substitute.For<IFinancialDocumentNumberAllocator>();
        allocator.AllocateAsync(tenantId, FinancialDocumentType.Invoice, "2026", Arg.Any<CancellationToken>()).Returns(4L);
        var transaction = Substitute.For<IUnitOfWorkTransaction>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.BeginTransactionAsync(Arg.Any<CancellationToken>()).Returns(transaction);
        var handler = new IssueInvoiceHandler(
            repository,
            allocator,
            unitOfWork,
            new FixedTimeProvider(now),
            Substitute.For<ILogger<IssueInvoiceHandler>>());

        var result = await handler.HandleAsync(new IssueInvoiceCommand(tenantId, invoice.Id), CancellationToken.None);

        result.ShouldNotBeNull().PublicNumber.ShouldBe("INV-2026-000004");
        invoice.Status.ShouldBe(InvoiceStatus.Issued);
        await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    private sealed class FixedTimeProvider(DateTimeOffset value) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => value;
    }
}
