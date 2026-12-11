namespace BackendProjectTemplate.Application.FinancialDocuments;

/// <summary>
/// An eligible operation cannot be documented because issuer configuration or recipient data is missing or invalid.
/// Retrying does not help: it needs operational remediation, after which the operation is replayed or reconciled.
/// Messages carry identifiers only, never addresses, tax identifiers or payloads.
/// </summary>
public sealed class FinancialDocumentIssuanceException(string message) : Exception(message);
