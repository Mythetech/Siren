using System.Text.Json;

namespace Siren.Components.Editing.Json;

/// <summary>
/// A property an object can have.
/// </summary>
public sealed record JsonSchemaProperty(string Name, JsonSchemaPart Value, bool IsRequired);

/// <summary>
/// A value the schema names.
/// </summary>
/// <param name="Json">The value as it is written in JSON.</param>
/// <param name="Note">What it is, such as the default, or null.</param>
public sealed record JsonSchemaValue(string Json, string? Note = null);

/// <summary>
/// What a schema says about one place in a document. With no schema for the place, everything about it is empty.
/// </summary>
public sealed class JsonSchemaPart
{
    private readonly JsonSchema _schema;
    private readonly IReadOnlyList<JsonElement> _parts;
    private IReadOnlyList<JsonSchemaProperty>? _properties;
    private IReadOnlyList<JsonSchemaValue>? _values;
    private IReadOnlyList<string>? _types;

    internal JsonSchemaPart(JsonSchema schema, IReadOnlyList<JsonElement> parts)
    {
        _schema = schema;
        _parts = parts;
    }

    public IReadOnlyList<JsonSchemaProperty> Properties => _properties ??= ReadProperties();

    /// <summary>
    /// The values worth offering: a constant, the enum's, the default, the examples, and true and false.
    /// </summary>
    public IReadOnlyList<JsonSchemaValue> Values => _values ??= ReadValues();

    /// <summary>
    /// The types it can have, as the schema names them.
    /// </summary>
    public IReadOnlyList<string> Types => _types ??= ReadTypes();

    public string? Title => Text("title");

    public string? Description => Text("description");

    public JsonSchemaPart Property(string name)
    {
        var found = Named("properties").Select(properties => Member(properties, name)).OfType<JsonElement>().ToList();
        return _schema.Describe(found.Count > 0 ? found : Named("additionalProperties"));
    }

    public JsonSchemaPart Item(int index)
    {
        var schemas = new List<JsonElement>();
        foreach (var part in _parts)
        {
            // Older drafts list the first items under "items", newer ones under "prefixItems"
            var listed = Member(part, "prefixItems") ?? Member(part, "items");
            if (listed is { ValueKind: JsonValueKind.Array } list && index < list.GetArrayLength())
                schemas.Add(list[index]);
            else if (Member(part, "items") is { ValueKind: JsonValueKind.Object } rest)
                schemas.Add(rest);
        }

        return _schema.Describe(schemas);
    }

    /// <summary>
    /// The type in a few words, such as <c>array of string</c>, or null when the schema doesn't say.
    /// </summary>
    public string? DescribeType()
    {
        if (Types.Count == 0)
            return null;

        var format = Text("format");
        var types = Types.Select(type => type switch
        {
            "array" when Item(0).Types is [var item] => $"array of {item}",
            "string" or "integer" or "number" when format is not null => $"{type} ({format})",
            _ => type
        });

        return string.Join(" or ", types);
    }

    private IReadOnlyList<JsonSchemaProperty> ReadProperties()
    {
        var required = Named("required")
            .Where(list => list.ValueKind == JsonValueKind.Array)
            .SelectMany(list => list.EnumerateArray())
            .Where(name => name.ValueKind == JsonValueKind.String)
            .Select(name => name.GetString()!)
            .ToHashSet();

        return Named("properties")
            .Where(properties => properties.ValueKind == JsonValueKind.Object)
            .SelectMany(properties => properties.EnumerateObject())
            .Select(property => property.Name)
            .Distinct()
            .Select(name => new JsonSchemaProperty(name, Property(name), required.Contains(name)))
            .ToList();
    }

    private IReadOnlyList<JsonSchemaValue> ReadValues()
    {
        var values = new List<JsonSchemaValue>();
        values.AddRange(Named("default").Select(value => new JsonSchemaValue(JsonStrings.Write(value), "default")));
        values.AddRange(Named("const").Select(value => new JsonSchemaValue(JsonStrings.Write(value))));
        values.AddRange(Listed("enum").Select(value => new JsonSchemaValue(JsonStrings.Write(value))));
        values.AddRange(Named("example").Concat(Listed("examples"))
            .Select(value => new JsonSchemaValue(JsonStrings.Write(value), "example")));

        if (Types.Contains("boolean"))
            values.AddRange([new JsonSchemaValue("true"), new JsonSchemaValue("false")]);

        if (Types.Contains("null") || IsNullable)
            values.Add(new JsonSchemaValue("null"));

        return values.DistinctBy(value => value.Json).ToList();
    }

    private IReadOnlyList<string> ReadTypes()
    {
        var types = new List<string>();
        foreach (var part in _parts)
        {
            if (Member(part, "type") is { ValueKind: JsonValueKind.String } type)
                types.Add(type.GetString()!);
            else if (Member(part, "type") is { ValueKind: JsonValueKind.Array } several)
                types.AddRange(several.EnumerateArray().Where(t => t.ValueKind == JsonValueKind.String).Select(t => t.GetString()!));
            else if (Member(part, "properties") is not null)
                types.Add("object");
            else if (Member(part, "items") is not null)
                types.Add("array");

        }

        // It adds null to a type, and says nothing when the type isn't known
        if (IsNullable && types.Count > 0)
            types.Add("null");

        return types.Distinct().OrderBy(type => type == "null").ToList();
    }

    // OpenAPI 3.0's way of saying a value can be null
    private bool IsNullable => Named("nullable").Any(value => value.ValueKind == JsonValueKind.True);

    private IEnumerable<JsonElement> Named(string keyword) => _parts.Select(part => Member(part, keyword)).OfType<JsonElement>();

    private IEnumerable<JsonElement> Listed(string keyword)
        => Named(keyword).Where(list => list.ValueKind == JsonValueKind.Array).SelectMany(list => list.EnumerateArray());

    private string? Text(string keyword)
        => Named(keyword).FirstOrDefault(value => value.ValueKind == JsonValueKind.String) is { ValueKind: JsonValueKind.String } text
            ? text.GetString()
            : null;

    private static JsonElement? Member(JsonElement value, string name)
        => value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var member) ? member : null;
}
