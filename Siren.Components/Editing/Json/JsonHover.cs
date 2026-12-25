using Mythetech.Editor.Core;

namespace Siren.Components.Editing.Json;

/// <summary>
/// Tells what a schema says about the property under the pointer.
/// </summary>
public static class JsonHover
{
    public static HoverContent? Describe(string text, int position, JsonSchema? schema)
    {
        // The pointer is over the character after a position, and a name starts at its quote
        if (schema is null || JsonPlace.Find(text, LooseJsonReader.Read(text), position + 1) is not JsonNamePlace { Current: { } property } place)
            return null;

        var known = JsonCompletion.Describe(schema, place.Path)?.Properties.FirstOrDefault(p => p.Name == property.Name);
        if (known is null)
            return null;

        var type = known.Value.DescribeType();
        var blocks = new List<HoverBlock>
        {
            HoverBlock.Code(
                new HoverRun(known.Name, TokenColor.Property),
                new HoverRun(type is null ? "" : $": {type}"),
                new HoverRun(known.IsRequired ? ", required" : ""))
        };

        if ((known.Value.Description ?? known.Value.Title) is { } description)
            blocks.Add(HoverBlock.Text(description));

        return new HoverContent(blocks, CompletionItemKind.Property);
    }
}
