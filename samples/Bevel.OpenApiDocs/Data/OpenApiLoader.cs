using System.Text.RegularExpressions;
using Bevel;
using Microsoft.OpenApi;

namespace Bevel.OpenApiDocs.Data;

public sealed record ApiTag(string Slug, string Name, string Description);

public sealed record OpenApiSpec(string RawJson, IReadOnlyList<ApiTag> Tags);

public sealed class OpenApiLoader : IBevelDataLoader<OpenApiSpec>
{
    public string Name => "OpenApi";

    public async Task<OpenApiSpec> LoadAsync(
        BevelLoadContext context,
        CancellationToken cancellationToken = default)
    {
        var path = context.ResolvePath("Data/OpenApi/openapi.json");
        context.RegisterInputFile(path);

        if (!File.Exists(path))
            return new OpenApiSpec("{}", []);

        var raw = await File.ReadAllTextAsync(path, cancellationToken);
        var result = OpenApiDocument.Parse(raw, "json");
        var doc = result.Document;

        if (doc is null)
            return new OpenApiSpec(raw, []);

        var descriptions = (doc.Tags is { Count: > 0 } ? doc.Tags : Enumerable.Empty<OpenApiTag>())
            .Where(t => !string.IsNullOrWhiteSpace(t.Name))
            .ToDictionary(
                t => t.Name!,
                t => t.Description ?? "",
                StringComparer.OrdinalIgnoreCase);

        var tagNames = (doc.Paths is { Count: > 0 } ? doc.Paths.Values : Enumerable.Empty<IOpenApiPathItem>())
            .SelectMany(p => p.Operations is { Count: > 0 } ? p.Operations.Values : Enumerable.Empty<OpenApiOperation>())
            .Select(op => op.Tags?.FirstOrDefault()?.Name ?? "General")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Keep spec tag order first, then any extra tags alphabetically.
        var specOrder = (doc.Tags is { Count: > 0 } ? doc.Tags : Enumerable.Empty<OpenApiTag>())
            .Select(t => t.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .ToList();

        var ordered = tagNames
            .OrderBy(n =>
            {
                var index = specOrder.FindIndex(s => string.Equals(s, n, StringComparison.OrdinalIgnoreCase));
                return index >= 0 ? index : int.MaxValue;
            })
            .ThenBy(n => n, StringComparer.OrdinalIgnoreCase)
            .Select(name => new ApiTag(
                Slug: ToSlug(name),
                Name: name,
                Description: descriptions.GetValueOrDefault(name, "")))
            .ToList();

        return new OpenApiSpec(raw, ordered);
    }

    private static string ToSlug(string value)
        => Regex.Replace(value.ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');
}
