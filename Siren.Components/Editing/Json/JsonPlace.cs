namespace Siren.Components.Editing.Json;

/// <summary>
/// A step from a value into one it holds: an object's property, or an array's item.
/// </summary>
internal readonly record struct JsonStep(string? Property, int Index)
{
    public static JsonStep To(string property) => new(property, 0);

    public static JsonStep To(int index) => new(null, index);
}

/// <summary>
/// Where a position is in JSON: at a property's name or at a value.
/// </summary>
/// <param name="Path">The way from the root to the object whose name it is, or to the value.</param>
internal abstract record JsonPlace(IReadOnlyList<JsonStep> Path)
{
    /// <summary>
    /// Finds the place, or null where neither a name nor a value can go.
    /// </summary>
    public static JsonPlace? Find(string text, LooseJsonValue? root, int position)
    {
        var path = new List<JsonStep>();
        var value = root;
        LooseJsonProperty? property = null;

        while (value is { Kind: LooseJsonKind.Object or LooseJsonKind.Array } container && container.Holds(position))
        {
            if (container.Kind == LooseJsonKind.Array)
            {
                var slot = container.Commas.LastOrDefault(comma => comma < position, container.Start);
                property = null;
                value = container.Items.FirstOrDefault(item => item.Start > slot && item.Start <= position);
                path.Add(JsonStep.To(container.Commas.Count(comma => comma < position)));
                continue;
            }

            property = container.Properties.FirstOrDefault(p => position > p.NameStart && position <= p.End);
            if (property is null || IsPastValue(text, property, position))
                return new JsonNamePlace(path, container, null);

            if (property.IsOnName(position))
                return new JsonNamePlace(path, container, property);

            if (property.Colon is not { } colon || position <= colon)
                return null;

            value = property.Value is { } typed && typed.Start <= position ? typed : null;
            path.Add(JsonStep.To(property.Name));
        }

        var canComplete = value switch
        {
            null => true,
            { Kind: LooseJsonKind.Scalar } => value.Touches(position),
            { Kind: LooseJsonKind.String } => value.Holds(position) && value.Touches(position),
            // Beside an object or an array there is nothing to complete, only inside one
            _ => false
        };

        return canComplete ? new JsonValuePlace(path, property, value) : null;
    }

    // On a later line than the last value, the next name is what goes here, comma or not
    private static bool IsPastValue(string text, LooseJsonProperty property, int position)
        => property.Value is { IsClosed: true } value && position > value.End
            && text.AsSpan(value.End, position - value.End).Contains('\n');
}

/// <param name="Path">The way to the object.</param>
/// <param name="Object">The object the name belongs to.</param>
/// <param name="Current">The property whose name the position is on, or null between properties.</param>
internal sealed record JsonNamePlace(IReadOnlyList<JsonStep> Path, LooseJsonValue Object, LooseJsonProperty? Current) : JsonPlace(Path);

/// <param name="Path">The way to the value.</param>
/// <param name="Property">The property whose value it is, or null for an item or the root.</param>
/// <param name="Current">The string or bare word the position is on, or null before anything is typed.</param>
internal sealed record JsonValuePlace(IReadOnlyList<JsonStep> Path, LooseJsonProperty? Property, LooseJsonValue? Current) : JsonPlace(Path);
