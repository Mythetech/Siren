using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.OpenApi;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Microsoft.OpenApi.Writers;
using Mythetech.Editor;
using Siren.Components.Editing;

namespace Siren.Collections;

/// <summary>
/// Turns the schema of an operation's body into a JSON Schema that stands on its own, with the definitions it refers to.
/// </summary>
public static class OpenApiSchemaWriter
{
    private const string AnyMediaType = "*/*";
    private const int MaxTextLength = 200;
    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK";

    private static readonly JsonSerializerOptions Compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// The schema of the JSON body the operation takes, or null when it takes none.
    /// </summary>
    public static OpenApiSchema? BodySchema(OpenApiOperation operation)
        => (operation.RequestBody?.Content ?? new Dictionary<string, OpenApiMediaType>())
            .Where(content => content.Key == AnyMediaType || BodyLanguage.KindOf(content.Key) == EditorLanguage.Json)
            .Select(content => content.Value?.Schema)
            .FirstOrDefault(schema => schema is not null);

    /// <summary>
    /// Writes the schema in at most <paramref name="maxLength"/> characters. Definitions that don't fit are left out,
    /// the ones furthest from the body first, and null is returned when even the body's own doesn't.
    /// </summary>
    public static string? Write(OpenApiSchema schema, int maxLength)
    {
        var definitions = new JsonObject();
        var referred = new List<OpenApiSchema>();
        var known = new HashSet<string>();
        var root = Convert(schema);
        var length = Length(root) + "\"$defs\":{},".Length;

        for (var next = 0; next < referred.Count; next++)
        {
            var count = referred.Count;
            var name = referred[next].Reference.Id;
            var definition = ConvertContent(referred[next]);
            var added = Length(definition) + Length(name) + ":,".Length;

            if (length + added <= maxLength)
            {
                length += added;
                definitions[name] = definition;
                continue;
            }

            // What only a left out definition refers to is not needed either
            known.ExceptWith(referred.Skip(count).Select(schema => schema.Reference.Id));
            referred.RemoveRange(count, referred.Count - count);
        }

        if (length > maxLength || (schema.Reference?.Id is { } id && !definitions.ContainsKey(id)))
            return null;

        if (definitions.Count > 0)
            root["$defs"] = definitions;

        return root.ToJsonString(Compact);

        JsonObject Convert(OpenApiSchema part)
        {
            if (part.Reference?.Id is not { } name)
                return ConvertContent(part);

            if (known.Add(name))
                referred.Add(part);

            return new JsonObject { ["$ref"] = $"#/$defs/{Uri.EscapeDataString(name.Replace("~", "~0").Replace("/", "~1"))}" };
        }

        JsonObject ConvertContent(OpenApiSchema part)
        {
            var json = new JsonObject();
            Set(json, "type", part.Type);
            Set(json, "format", part.Format);
            Set(json, "title", Shorten(part.Title));
            Set(json, "description", Shorten(part.Description));
            Set(json, "default", ToJson(part.Default));
            Set(json, "example", ToJson(part.Example));

            if (part.Nullable)
                json["nullable"] = true;

            if (part.Enum is { Count: > 0 })
                json["enum"] = new JsonArray([.. part.Enum.Select(ToJson)]);

            // A property only responses carry is no part of a body
            var properties = (part.Properties ?? new Dictionary<string, OpenApiSchema>()).Where(p => p.Value is { ReadOnly: false }).ToList();
            if (properties.Count > 0)
                json["properties"] = new JsonObject(properties.Select(p => KeyValuePair.Create<string, JsonNode?>(p.Key, Convert(p.Value))));

            if (part.Required is { Count: > 0 })
                json["required"] = new JsonArray([.. part.Required.Select(name => (JsonNode)name)]);

            if (part.Items is not null)
                json["items"] = Convert(part.Items);

            if (part.AdditionalProperties is not null)
                json["additionalProperties"] = Convert(part.AdditionalProperties);

            SetAll(json, "allOf", part.AllOf);
            SetAll(json, "anyOf", part.AnyOf);
            SetAll(json, "oneOf", part.OneOf);
            return json;
        }

        void SetAll(JsonObject json, string keyword, IList<OpenApiSchema>? parts)
        {
            if (parts is { Count: > 0 })
                json[keyword] = new JsonArray([.. parts.Select(Convert)]);
        }
    }

    private static void Set(JsonObject json, string keyword, JsonNode? value)
    {
        if (value is not null)
            json[keyword] = value;
    }

    private static string? Shorten(string? text) => text is { Length: > MaxTextLength } ? $"{text[..MaxTextLength]}…" : text;

    private static JsonNode? ToJson(IOpenApiAny? value)
    {
        switch (value)
        {
            case null:
                return null;
            case OpenApiObject members:
                return new JsonObject(members.Select(member => KeyValuePair.Create(member.Key, ToJson(member.Value))));
            case OpenApiArray items:
                return new JsonArray([.. items.Select(ToJson)]);
            // The library would write every time with seven decimals and a numeric offset
            case OpenApiDateTime { Value: var time }:
                return time.Offset == TimeSpan.Zero
                    ? time.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture)
                    : time.ToString(TimeFormat, CultureInfo.InvariantCulture);
        }

        using var text = new StringWriter();
        value.Write(new OpenApiJsonWriter(text), OpenApiSpecVersion.OpenApi3_0);
        return JsonNode.Parse(text.ToString());
    }

    private static int Length(JsonNode json) => json.ToJsonString(Compact).Length;
}
