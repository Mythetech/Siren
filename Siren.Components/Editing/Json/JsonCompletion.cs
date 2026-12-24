using Mythetech.Editor.Core;

namespace Siren.Components.Editing.Json;

/// <summary>
/// Completes property names and values in JSON: from its schema, or where that says nothing, from what the document
/// has in places like it. A variable in place of a name or a value is taken as it is written, and never looked into.
/// </summary>
public static class JsonCompletion
{
    private const int MaxValueLength = 200;
    private const int MaxSimilar = 100;

    public static IReadOnlyList<CompletionItem> Complete(TemplatedJson json, int position, JsonSchema? schema)
    {
        var root = LooseJsonReader.Read(json.Covered);

        return JsonPlace.Find(json.Covered, root, position) switch
        {
            JsonNamePlace { Current: { } name } when IsStandIn(json, name.NameStart, name.NameEnd) => [],
            JsonValuePlace { Current: { } value } when IsStandIn(json, value.Start, value.End) => [],
            JsonNamePlace place => CompleteName(json, position, place, root, Describe(schema, place.Path)),
            JsonValuePlace place => CompleteValue(json, position, place, root, Describe(schema, place.Path)),
            _ => []
        };
    }

    private static bool IsStandIn(TemplatedJson json, int start, int end) => json.Covered.AsSpan(start, end - start).Contains(TemplatedJson.Filler);

    internal static JsonSchemaPart? Describe(JsonSchema? schema, IReadOnlyList<JsonStep> path)
        => path.Aggregate(schema?.Root, (part, step) => step.Property is { } name ? part?.Property(name) : part?.Item(step.Index));

    private static IReadOnlyList<CompletionItem> CompleteName(
        TemplatedJson json, int position, JsonNamePlace place, LooseJsonValue? root, JsonSchemaPart? schema)
    {
        var taken = place.Object.Properties.Where(p => p != place.Current).Select(p => p.Name).ToHashSet();
        var isQuoted = place.Current?.Quotes > 0;
        var range = place.Current is { } current
            ? new CompletionRange(isQuoted ? current.NameStart + 1 : current.NameStart, current.Quotes == 1 ? position : current.NameEnd)
            : new CompletionRange(position, position);
        var hasColon = place.Current?.Colon is not null;
        var comma = Comma(json.Covered, range.To);

        var offered = schema is { Properties.Count: > 0 }
            ? schema.Properties.Select(p => new Offer(p.Name, Note(p), ValueSnippet(p.Value), HasChoices(p.Value)))
            : NamesInSimilarObjects(json, root, place);

        return offered
            .Where(offer => !taken.Contains(offer.Name))
            .Take(MaxSimilar)
            .Select((offer, index) =>
            {
                var name = JsonStrings.Quote(offer.Name);
                var insert = Escape(isQuoted ? name[1..] : name) + (hasColon ? "" : $": {offer.Value}{comma}");
                return new CompletionItem(offer.Name, CompletionItemKind.Property, offer.Note, insert, SortText: Order(index),
                    Range: range, IsSnippet: true, ReopensCompletion: !hasColon && offer.HasChoices);
            })
            .ToList();
    }

    private static IReadOnlyList<CompletionItem> CompleteValue(
        TemplatedJson json, int position, JsonValuePlace place, LooseJsonValue? root, JsonSchemaPart? schema)
    {
        var isString = place.Current?.Kind == LooseJsonKind.String;
        var range = place.Current is { } current
            ? new CompletionRange(isString ? current.Start + 1 : current.Start, isString && !current.IsClosed ? position : current.End)
            : new CompletionRange(position, position);
        var comma = Comma(json.Covered, range.To);

        var values = schema is { Values.Count: > 0 } ? schema.Values
            : schema is { Types.Count: > 0 } ? []
            : ValuesOfSameName(json, root, place);

        return values
            .Where(value => value.Json.Length <= MaxValueLength && (!isString || value.Json.StartsWith('"')))
            .Take(MaxSimilar)
            .Select((value, index) =>
            {
                var bare = JsonStrings.Decode(value.Json, isClosed: true);
                return new CompletionItem(isString ? bare : value.Json, Kind(value.Json), value.Note,
                    (isString ? value.Json[1..] : value.Json) + comma, FilterText: bare, SortText: Order(index), Range: range);
            })
            .ToList();
    }

    private sealed record Offer(string Name, string? Note, string Value, bool HasChoices = false);

    private static string? Note(JsonSchemaProperty property) => (property.Value.DescribeType(), property.IsRequired) switch
    {
        ({ } type, true) => $"{type}, required",
        (null, true) => "required",
        var (type, _) => type
    };

    private static bool HasChoices(JsonSchemaPart value) => value.Values.Count > 1 && Preset(value) is null;

    // The only value it can have, or the one it has unless told otherwise. A null says little where another type goes too
    private static string? Preset(JsonSchemaPart value)
        => value.Values is [var first, ..] && (value.Values.Count == 1 || first.Note == "default") && first.Json.Length <= MaxValueLength
            && (first.Json != "null" || value.Types is [] or ["null"])
            ? first.Json
            : null;

    private static string ValueSnippet(JsonSchemaPart value)
    {
        if (Preset(value) is { } preset)
            return $"${{1:{Escape(preset)}}}";

        return value.Types.FirstOrDefault() switch
        {
            "string" => "\"$1\"",
            "object" => "{$1}",
            "array" => "[$1]",
            "integer" or "number" => "${1:0}",
            _ => "$1"
        };
    }

    // An array's other items, or the other values of the same property, mostly share a shape
    private static IEnumerable<Offer> NamesInSimilarObjects(TemplatedJson json, LooseJsonValue? root, JsonNamePlace place)
    {
        var similar = place.Path is [.., { Property: { } name }]
            ? Everything(root).SelectMany(value => value.Properties).Where(p => p.Name == name).Select(p => p.Value)
            : Everything(root).Where(value => value.Items.Contains(place.Object)).SelectMany(array => array.Items);

        return similar
            .OfType<LooseJsonValue>()
            .Where(value => value != place.Object)
            .SelectMany(value => value.Properties)
            .Where(property => property.Quotes == 2 && property.Value is not null && !IsStandIn(json, property.NameStart, property.NameEnd))
            .DistinctBy(property => property.Name)
            .Select(property => new Offer(property.Name, null, property.Value!.Kind switch
            {
                LooseJsonKind.String when !IsStandIn(json, property.Value.Start, property.Value.End) => "\"$1\"",
                LooseJsonKind.Object => "{$1}",
                LooseJsonKind.Array => "[$1]",
                _ => "$1"
            }));
    }

    private static IEnumerable<JsonSchemaValue> ValuesOfSameName(TemplatedJson json, LooseJsonValue? root, JsonValuePlace place)
        => place.Path is [.., { Property: { } name }]
            ? Everything(root)
                .SelectMany(value => value.Properties)
                .Where(property => property != place.Property && property.Name == name)
                .Select(property => property.Value)
                .Where(value => value is { IsClosed: true, Kind: LooseJsonKind.String or LooseJsonKind.Scalar })
                .Select(value => new JsonSchemaValue(json.Text[value!.Start..value.End]))
                .DistinctBy(value => value.Json)
            : [];

    private static IEnumerable<LooseJsonValue> Everything(LooseJsonValue? root)
    {
        var pending = new Stack<LooseJsonValue>();
        if (root is not null)
            pending.Push(root);

        while (pending.TryPop(out var value))
        {
            yield return value;
            foreach (var inner in value.Items.Concat(value.Properties.Select(p => p.Value).OfType<LooseJsonValue>()).Reverse())
                pending.Push(inner);
        }
    }

    // What is inserted before another property needs a comma that may not be there yet
    private static string Comma(string text, int end) => LooseJsonReader.NextCharacter(text, end) == '"' ? "," : "";

    private static CompletionItemKind Kind(string json) => json is "true" or "false" or "null" ? CompletionItemKind.Keyword : CompletionItemKind.Value;

    private static string Order(int index) => index.ToString("D4");

    private static string Escape(string text) => text.Replace("\\", "\\\\").Replace("$", "\\$").Replace("}", "\\}");
}
