namespace BackendProjectTemplate.Consumer.Exports;

public sealed class ExportResourceLimitExceededException(string message) : Exception(message);
