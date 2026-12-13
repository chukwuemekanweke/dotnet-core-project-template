using System.Text.Json;

namespace BackendProjectTemplate.Domain.Exports;

public static class ExportParametersSerializer
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public static string Serialize<TParameters>(TParameters parameters) =>
        JsonSerializer.Serialize(parameters, SerializerOptions);

    public static TParameters Deserialize<TParameters>(string parametersJson) =>
        JsonSerializer.Deserialize<TParameters>(parametersJson, SerializerOptions)
        ?? throw new InvalidOperationException("The export parameters are invalid.");
}
