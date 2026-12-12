using BackendProjectTemplate.Application.FinancialDocuments.Features.GetInvoice;
using BackendProjectTemplate.Application.FinancialDocuments.Features.ListInvoices;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Subscriptions;
using Microsoft.Extensions.Logging;
using Shouldly;
using static BackendProjectTemplate.Application.UnitTests.FinancialDocuments.Reading.ReadingTestData;

namespace BackendProjectTemplate.Application.UnitTests.FinancialDocuments.Reading;

public sealed class When_HandlingCustomerInvoiceReads_Should
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid StakeholderId = Guid.NewGuid();
    private readonly IFinancialDocumentReadModelRepository repository = Substitute.For<IFinancialDocumentReadModelRepository>();

    [Fact]
    public async Task ScopeListToTheAuthenticatedActorAndDeriveOverdueAtTheCurrentTime()
    {
        InvoiceListRequest? captured = null;
        var overdue = Invoice(dueAtUtc: Now.AddMinutes(-1), collection: Collection(SubscriptionRenewalStatus.RetryScheduled));
        var next = new FinancialDocumentListPosition(Now.AddDays(-3), null, null, overdue.Id);
        repository.ListInvoicesAsync(Arg.Do<InvoiceListRequest>(request => captured = request), Arg.Any<CancellationToken>())
            .Returns(new InvoiceListPage([overdue], next));
        var handler = new ListInvoicesHandler(repository, new FixedTimeProvider(Now));

        var response = await handler.HandleAsync(
            new ListInvoicesCommand(Actor(), BillingAccountOwnerType.Tenant, InvoiceDisplayStatus.Overdue, null, null, null, 20),
            CancellationToken.None);

        captured.ShouldNotBeNull();
        captured.Scope.IsAdministrative.ShouldBeFalse();
        captured.Scope.CustomerTenantId.ShouldBe(TenantId);
        captured.Scope.CustomerStakeholderId.ShouldBe(StakeholderId);
        captured.Scope.CustomerOwnerType.ShouldBe(BillingAccountOwnerType.Tenant);
        captured.NowUtc.ShouldBe(Now);
        captured.Status.ShouldBe(InvoiceDisplayStatus.Overdue);
        captured.Limit.ShouldBe(20);
        captured.After.ShouldBeNull();
        captured.SortBy.ShouldBe(InvoiceSortField.IssuedAt);
        captured.SortDirection.ShouldBe(FinancialDocumentSortDirection.Descending);
        response.NextCursor.ShouldNotBeNull();
        var item = response.Items.ShouldHaveSingleItem();
        item.Status.ShouldBe(nameof(InvoiceStatus.Issued));
        item.DisplayStatus.ShouldBe(nameof(InvoiceDisplayStatus.Overdue));
        item.IsOverdue.ShouldBeTrue();
        item.AmountDue.ShouldBe(12_500m);
        item.Payment.IsPayable.ShouldBeFalse();
    }

    [Fact]
    public async Task ReturnNullForAnInaccessibleInvoice()
    {
        repository.GetInvoiceAsync(Arg.Any<FinancialDocumentAccessScope>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns((InvoiceDetailReadModel?)null);
        var handler = new GetInvoiceHandler(
            repository,
            new FixedTimeProvider(Now),
            Substitute.For<ILogger<GetInvoiceHandler>>());

        var response = await handler.HandleAsync(new GetInvoiceCommand(Guid.NewGuid(), Actor()), CancellationToken.None);

        response.ShouldBeNull();
        await repository.Received(1).GetInvoiceAsync(
            Arg.Is<FinancialDocumentAccessScope>(scope =>
                scope.CustomerTenantId == TenantId && scope.CustomerStakeholderId == StakeholderId),
            Arg.Any<Guid>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RejectActorsWithoutTenantOrStakeholder()
    {
        var handler = new ListInvoicesHandler(repository, new FixedTimeProvider(Now));

        await Should.ThrowAsync<InvalidOperationException>(() => handler.HandleAsync(
            new ListInvoicesCommand(new ActorContext(StakeholderId, null, "c", "f"), null, null, null, null, null, 20),
            CancellationToken.None));
        await repository.DidNotReceiveWithAnyArgs().ListInvoicesAsync(default!, default);
    }

    private static ActorContext Actor() => new(StakeholderId, TenantId, "correlation", "flow");

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
