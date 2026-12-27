namespace BackendProjectTemplate.Consumer.Exports;

public sealed class ExportGenerationRejectedException(string failureCode, Exception? innerException = null)
    : Exception("The export cannot be generated from its persisted request.", innerException)
{
    public string FailureCode { get; } = failureCode;
}
