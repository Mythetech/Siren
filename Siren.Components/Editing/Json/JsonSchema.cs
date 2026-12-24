using System.Text.Json;

namespace Siren.Components.Editing.Json;

/// <summary>
/// A JSON Schema, read for what it says can go where. Takes OpenAPI's dialect too, and follows references inside itself.
/// </summary>
public sealed class JsonSchema
{
    private static readonly string[] Combinations = ["allOf", "anyOf", "oneOf"];

    // More than any real schema needs, so that one that refers to itself in many ways can't run away
    private const int MaxParts = 256;

    private readonly JsonElement _document;

    private JsonSchema(JsonElement document)
    {
        _document = document;
        Root = Describe([document]);
    }

    public JsonSchemaPart Root { get; }

    public static JsonSchema? TryParse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object ? new JsonSchema(document.RootElement.Clone()) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// What the schema says about a value, given every schema that may apply to it.
    /// </summary>
    internal JsonSchemaPart Describe(IEnumerable<JsonElement> schemas)
    {
        var parts = new List<JsonElement>();
        var followed = new HashSet<string>();

        foreach (var schema in schemas)
            Collect(schema, parts, followed);

        return new JsonSchemaPart(this, parts);
    }

    private void Collect(JsonElement schema, List<JsonElement> parts, HashSet<string> followed)
    {
        if (schema.ValueKind != JsonValueKind.Object || parts.Count >= MaxParts)
            return;

        if (schema.TryGetProperty("$ref", out var reference) && reference.ValueKind == JsonValueKind.String)
        {
            var pointer = reference.GetString()!;
            if (followed.Add(pointer) && Resolve(pointer) is { } target)
                Collect(target, parts, followed);
        }

        if (parts.Count < MaxParts)
            parts.Add(schema);

        foreach (var combination in Combinations)
        {
            if (!schema.TryGetProperty(combination, out var choices) || choices.ValueKind != JsonValueKind.Array)
                continue;

            foreach (var choice in choices.EnumerateArray())
                Collect(choice, parts, followed);
        }
    }

    private JsonElement? Resolve(string pointer)
    {
        if (pointer == "#")
            return _document;

        if (!pointer.StartsWith("#/", StringComparison.Ordinal))
            return null;

        var target = _document;
        foreach (var token in pointer[2..].Split('/'))
        {
            var name = Uri.UnescapeDataString(token).Replace("~1", "/").Replace("~0", "~");
            if (target.ValueKind != JsonValueKind.Object || !target.TryGetProperty(name, out target))
                return null;
        }

        return target;
    }
}
