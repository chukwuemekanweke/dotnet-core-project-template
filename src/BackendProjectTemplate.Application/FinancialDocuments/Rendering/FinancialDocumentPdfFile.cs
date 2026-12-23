namespace BackendProjectTemplate.Application.FinancialDocuments.Rendering;

public sealed record FinancialDocumentPdfFile(byte[] Content, string FileName);
