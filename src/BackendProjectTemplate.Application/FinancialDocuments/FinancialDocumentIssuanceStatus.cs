namespace BackendProjectTemplate.Application.FinancialDocuments;

public enum FinancialDocumentIssuanceStatus
{
    /// <summary>Documents are required and the issuance context is complete.</summary>
    Resolved = 1,

    /// <summary>Automatic issuance is explicitly disabled for the tenant (or the project fallback is off).</summary>
    Disabled = 2,

    /// <summary>The operation predates the activation boundary and is never documented automatically.</summary>
    BeforeActivationBoundary = 3
}
