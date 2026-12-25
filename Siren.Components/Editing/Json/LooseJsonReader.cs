namespace Siren.Components.Editing.Json;

/// <summary>
/// Reads JSON that may still be being typed: what is missing or misplaced is stepped over, not refused.
/// </summary>
internal sealed class LooseJsonReader
{
    private const int MaxDepth = 256;

    private readonly string _text;
    private int _at;

    private LooseJsonReader(string text) => _text = text;

    public static LooseJsonValue? Read(string text)
    {
        var reader = new LooseJsonReader(text);
        reader.SkipSpace();
        return reader.ReadValue(0);
    }

    /// <summary>
    /// The first character at or after <paramref name="from"/> that is not a space or in a comment, or null at the end.
    /// </summary>
    public static char? NextCharacter(string text, int from)
    {
        var reader = new LooseJsonReader(text) { _at = from };
        reader.SkipSpace();
        return reader.Current;
    }

    private char? Current => _at < _text.Length ? _text[_at] : null;

    private LooseJsonValue? ReadValue(int depth) => Current switch
    {
        null or ',' or ':' or '}' or ']' => null,
        '{' or '[' when depth == MaxDepth => SkipRest(),
        '{' => ReadObject(depth + 1),
        '[' => ReadArray(depth + 1),
        '"' => ReadString(),
        _ => ReadScalar()
    };

    private LooseJsonValue? SkipRest()
    {
        _at = _text.Length;
        return null;
    }

    private LooseJsonValue ReadObject(int depth)
    {
        var start = _at++;
        var properties = new List<LooseJsonProperty>();

        while (true)
        {
            SkipSpace();
            switch (Current)
            {
                case null:
                    return Object(isClosed: false);
                case '}':
                    _at++;
                    return Object(isClosed: true);
                case ']':
                    // The object's own brace is missing, so this closes the array around it
                    return Object(isClosed: false);
                case ',' or ':':
                    _at++;
                    break;
                case '{' or '[':
                    ReadValue(depth);
                    break;
                default:
                    properties.Add(ReadProperty(depth));
                    break;
            }
        }

        LooseJsonValue Object(bool isClosed) => new(LooseJsonKind.Object, start, _at, isClosed) { Properties = properties };
    }

    private LooseJsonProperty ReadProperty(int depth)
    {
        var isQuoted = Current == '"';
        var name = isQuoted ? ReadString() : ReadScalar();
        SkipSpace();

        int? colon = null;
        LooseJsonValue? value = null;
        if (Current == ':')
        {
            colon = _at++;
            SkipSpace();
            if (!IsAtName())
                value = ReadValue(depth);

            SkipSpace();
        }

        var quotes = !isQuoted ? 0 : name.IsClosed ? 2 : 1;
        return new LooseJsonProperty(Decode(name), name.Start, name.End, quotes, colon, value, _at);
    }

    // A string with a colon after it is the next property's name, and this property has no value yet
    private bool IsAtName()
    {
        if (Current != '"')
            return false;

        var start = _at;
        ReadString();
        SkipSpace();
        var isName = Current == ':';
        _at = start;
        return isName;
    }

    private LooseJsonValue ReadArray(int depth)
    {
        var start = _at++;
        var items = new List<LooseJsonValue>();
        var commas = new List<int>();

        while (true)
        {
            SkipSpace();
            switch (Current)
            {
                case null:
                    return Array(isClosed: false);
                case ']':
                    _at++;
                    return Array(isClosed: true);
                case '}':
                    return Array(isClosed: false);
                case ',':
                    commas.Add(_at++);
                    break;
                case ':':
                    _at++;
                    break;
                default:
                    if (ReadValue(depth) is { } item)
                        items.Add(item);
                    break;
            }
        }

        LooseJsonValue Array(bool isClosed)
            => new(LooseJsonKind.Array, start, _at, isClosed) { Items = items, Commas = commas };
    }

    private LooseJsonValue ReadString()
    {
        var start = _at++;
        while (Current is { } character and not ('\n' or '\r'))
        {
            _at++;
            if (character == '"')
                return new LooseJsonValue(LooseJsonKind.String, start, _at, IsClosed: true);

            if (character == '\\' && Current is not (null or '\n' or '\r'))
                _at++;
        }

        return new LooseJsonValue(LooseJsonKind.String, start, _at, IsClosed: false);
    }

    private LooseJsonValue ReadScalar()
    {
        var start = _at++;
        while (Current is { } character && !char.IsWhiteSpace(character) && character is not (',' or ':' or '"' or '{' or '}' or '[' or ']' or '/'))
            _at++;

        return new LooseJsonValue(LooseJsonKind.Scalar, start, _at, IsClosed: true);
    }

    private void SkipSpace()
    {
        while (Current is { } character)
        {
            if (char.IsWhiteSpace(character))
                _at++;
            else if (character == '/' && _at + 1 < _text.Length && _text[_at + 1] == '/')
                _at = IndexOrEnd("\n", _at, 0);
            else if (character == '/' && _at + 1 < _text.Length && _text[_at + 1] == '*')
                _at = IndexOrEnd("*/", _at + 2, 2);
            else
                return;
        }
    }

    private int IndexOrEnd(string mark, int from, int past)
    {
        var index = _text.IndexOf(mark, Math.Min(from, _text.Length), StringComparison.Ordinal);
        return index < 0 ? _text.Length : index + past;
    }

    private string Decode(LooseJsonValue name) => JsonStrings.Decode(_text[name.Start..name.End], name.IsClosed);
}
