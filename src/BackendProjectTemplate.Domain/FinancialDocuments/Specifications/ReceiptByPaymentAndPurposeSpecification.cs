using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;

namespace BackendProjectTemplate.Domain.FinancialDocuments.Specifications;

public sealed class ReceiptByPaymentAndPurposeSpecification : Specification<Receipt>
{
    public ReceiptByPaymentAndPurposeSpecification(
        Guid tenantId,
        Guid paymentTransactionId,
        ReceiptIssuancePurpose issuancePurpose)
    {
        Where(receipt =>
            receipt.TenantId == tenantId &&
            receipt.PaymentTransactionId == paymentTransactionId &&
            receipt.IssuancePurpose == issuancePurpose);
    }
}
