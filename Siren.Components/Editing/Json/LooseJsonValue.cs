namespace Siren.Components.Editing.Json;

internal enum LooseJsonKind
{
    Object,
    Array,
    String,
    Scalar
}

/// <summary>
/// A value in JSON that may still be being typed, with where it is in the text.
/// </summary>
/// <param name="Start">Where its first character is.</param>
/// <param name="End">Just past its last character.</param>
/// <param name="IsClosed">Whether the quote, brace or bracket that ends it is there.</param>
internal sealed record LooseJsonValue(LooseJsonKind Kind, int Start, int End, bool IsClosed)
{
    public IReadOnlyList<LooseJsonProperty> Properties { get; init; } = [];

    public IReadOnlyList<LooseJsonValue> Items { get; init; } = [];

    /// <summary>
    /// Where an array's commas are, which tells an item's place even when the item isn't typed yet.
    /// </summary>
    public IReadOnlyList<int> Commas { get; init; } = [];

    public bool Holds(int position) => position > Start && (position < End || !IsClosed);

    public bool Touches(int position) => position >= Start && position <= End;
}

/// <summary>
/// A property of an object in JSON that may still be being typed.
/// </summary>
/// <param name="Name">The name, without quotes or escapes.</param>
/// <param name="NameStart">Where the name starts, at its quote when it has one.</param>
/// <param name="NameEnd">Just past the name and its closing quote.</param>
/// <param name="Quotes">How many of the name's two quotes are there.</param>
/// <param name="Colon">Where its colon is, or null before one is typed.</param>
/// <param name="Value">Its value, or null before one is typed.</param>
/// <param name="End">Where the property gives way to the next one: its comma, or the end of the object.</param>
internal sealed record LooseJsonProperty(
    string Name, int NameStart, int NameEnd, int Quotes, int? Colon, LooseJsonValue? Value, int End)
{
    public bool IsOnName(int position) => position > NameStart && (Quotes == 2 ? position < NameEnd : position <= NameEnd);
}
