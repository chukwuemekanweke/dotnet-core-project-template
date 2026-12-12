namespace BackendProjectTemplate.Application.FinancialDocuments.Reading;

public static class FinancialDocumentPaging
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    /// <summary>Upper bound on the page number, so offset paging can never request an unbounded scan.</summary>
    public const int MaxPage = 10_000;
}
