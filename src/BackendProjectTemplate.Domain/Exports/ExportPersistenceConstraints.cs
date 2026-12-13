namespace BackendProjectTemplate.Domain.Exports;

public static class ExportPersistenceConstraints
{
    public const string RequesterIdempotencyUniqueIndexName = "UX_ExportRequests_Requester_IdempotencyKey";
}
