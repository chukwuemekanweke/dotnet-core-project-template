using BackendProjectTemplate.Domain.FinancialDocuments;

namespace BackendProjectTemplate.Application.FinancialDocuments;

/// <summary>Verified evidence, or why the persisted records cannot prove the payment (identifiers only).</summary>
public sealed record VerifiedSettlementEvidenceResult(VerifiedSettlementEvidence? Evidence, string? RejectionReason)
{
    public static VerifiedSettlementEvidenceResult Verified(VerifiedSettlementEvidence evidence) => new(evidence, null);

    public static VerifiedSettlementEvidenceResult Rejected(string reason) => new(null, reason);
}
