namespace BackendProjectTemplate.Domain.Exports.Exceptions;

public sealed class ExportRequestOperationConflictException(string message, Exception innerException)
    : Exception(message, innerException);
