using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Siren.Components.Http.Comparison;

/// <summary>
/// Writes JSON one value to a line, so two responses compare by what they say and not by how they were written.
/// </summary>
internal static class JsonLayout
{
    private static readonly JsonWriterOptions Indented = new()
    {
        Indented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static JsonDocument? TryParse(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        try
        {
            return JsonDocument.Parse(text);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Indents the value. With <paramref name="keyOrder"/>, each object's keys follow the order that value's
    /// object in the same place has them in, since key order means nothing in JSON.
    /// </summary>
    public static string Indent(JsonElement value, JsonElement? keyOrder = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, Indented))
        {
            Write(writer, value, keyOrder);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static void Write(Utf8JsonWriter writer, JsonElement value, JsonElement? order)
    {
        if (order is not { } other || other.ValueKind != value.ValueKind)
        {
            value.WriteTo(writer);
        }
        else if (value.ValueKind == JsonValueKind.Object)
        {
            WriteObject(writer, value, other);
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            WriteArray(writer, value, other);
        }
        else
        {
            value.WriteTo(writer);
        }
    }

    private static void WriteArray(Utf8JsonWriter writer, JsonElement value, JsonElement other)
    {
        writer.WriteStartArray();

        // Items past the end of the other list take the last item's order, as a list's items mostly share a shape
        JsonElement? order = null;
        using var others = other.EnumerateArray();
        foreach (var item in value.EnumerateArray())
        {
            if (others.MoveNext())
                order = others.Current;

            Write(writer, item, order);
        }

        writer.WriteEndArray();
    }

    private static void WriteObject(Utf8JsonWriter writer, JsonElement value, JsonElement other)
    {
        writer.WriteStartObject();

        foreach (var (property, order) in InOrderOf([.. value.EnumerateObject()], [.. other.EnumerateObject()]))
        {
            writer.WritePropertyName(property.Name);
            Write(writer, property.Value, order);
        }

        writer.WriteEndObject();
    }

    private static IEnumerable<(JsonProperty Property, JsonElement? Order)> InOrderOf(List<JsonProperty> properties, List<JsonProperty> others)
    {
        var places = new Dictionary<string, int>(others.Count);
        for (var i = 0; i < others.Count; i++)
            places.TryAdd(others[i].Name, i);

        var repeatsKeys = places.Count < others.Count || properties.DistinctBy(p => p.Name).Count() < properties.Count;
        if (repeatsKeys)
            return properties.Select(p => (p, (JsonElement?)null));

        var placed = new List<(int Place, JsonProperty Property, JsonElement? Order)>(properties.Count);
        var previous = -1;
        foreach (var property in properties)
        {
            var shared = places.TryGetValue(property.Name, out var place);

            // A key the other object lacks shares its neighbor's place, and the sort keeps it after that neighbor
            previous = shared ? place : previous;
            placed.Add((previous, property, shared ? others[place].Value : null));
        }

        return placed.OrderBy(p => p.Place).Select(p => (p.Property, p.Order));
    }
}
