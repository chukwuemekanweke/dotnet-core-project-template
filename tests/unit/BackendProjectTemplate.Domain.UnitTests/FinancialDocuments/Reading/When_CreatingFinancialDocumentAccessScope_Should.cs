using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.Domain.Payments;

namespace BackendProjectTemplate.Domain.UnitTests.FinancialDocuments.Reading;

public sealed class When_CreatingFinancialDocumentAccessScope_Should
{
    [Fact]
    public void RejectCustomerScopeWithoutTenantOrStakeholder()
    {
        Should.Throw<ArgumentException>(() => FinancialDocumentAccessScope.ForCustomer(Guid.Empty, Guid.NewGuid()));
        Should.Throw<ArgumentException>(() => FinancialDocumentAccessScope.ForCustomer(Guid.NewGuid(), Guid.Empty));
    }

    [Fact]
    public void DistinguishCustomerAndAdministrativeScopes()
    {
        var tenantId = Guid.NewGuid();
        var stakeholderId = Guid.NewGuid();

        var customer = FinancialDocumentAccessScope.ForCustomer(tenantId, stakeholderId, BillingAccountOwnerType.Tenant);

        customer.IsAdministrative.ShouldBeFalse();
        customer.CustomerTenantId.ShouldBe(tenantId);
        customer.CustomerStakeholderId.ShouldBe(stakeholderId);
        customer.CustomerOwnerType.ShouldBe(BillingAccountOwnerType.Tenant);
        FinancialDocumentAccessScope.Administrative.IsAdministrative.ShouldBeTrue();
        FinancialDocumentAccessScope.Administrative.CustomerTenantId.ShouldBeNull();
    }
}
