using Microsoft.OpenApi;

namespace Bevel.OpenApiDocs.Services;

public sealed class OpenApiDocs(ISiteData data)
{
    private readonly Lazy<OpenApiDocument> _document = new(() =>
        OpenApiDocument.Parse(data.OpenApi.RawJson, "json").Document ?? new OpenApiDocument());

    public OpenApiDocument Document => _document.Value;

    public string ServerUrl =>
        Document.Servers?.FirstOrDefault()?.Url?.TrimEnd('/') ?? "https://petstore3.swagger.io/api/v3";

    public int OperationCount(string tagName) => OperationsFor(tagName).Count();

    public IEnumerable<(string Path, HttpMethod Method, OpenApiOperation Operation)> OperationsFor(string tagName)
    {
        if (Document.Paths is null)
            yield break;

        foreach (var (path, item) in Document.Paths.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (item.Operations is null)
                continue;

            foreach (var (method, op) in item.Operations.OrderBy(o => MethodOrder(o.Key)))
            {
                var tag = op.Tags?.FirstOrDefault()?.Name ?? "General";
                if (tag.Equals(tagName, StringComparison.OrdinalIgnoreCase))
                    yield return (path, method, op);
            }
        }
    }

    public static string FormatSchemaType(IOpenApiSchema? schema)
    {
        if (schema is null)
            return "any";

        if (schema is OpenApiSchemaReference reference && !string.IsNullOrEmpty(reference.Reference.Id))
            return reference.Reference.Id;

        if (schema.Type == JsonSchemaType.Array && schema.Items is not null)
            return $"array<{FormatSchemaType(schema.Items)}>";

        var raw = schema.Type?.ToString().ToLowerInvariant();
        if (string.IsNullOrEmpty(raw))
            return "object";

        return !string.IsNullOrEmpty(schema.Format) ? $"{raw} ({schema.Format})" : raw;
    }

    private static int MethodOrder(HttpMethod method) => method.Method.ToUpperInvariant() switch
    {
        "POST" => 0,
        "GET" => 1,
        "PUT" => 2,
        "PATCH" => 3,
        "DELETE" => 4,
        _ => 5
    };
}
