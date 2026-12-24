using System.Text;
using System.Text.RegularExpressions;
using Siren.Components.Variables;

namespace Siren.Components.Editing;

/// <summary>
/// JSON with variables outside its strings, such as <c>{"id": {{userId}}}</c>, which is only JSON once they are filled in.
/// </summary>
public sealed partial class TemplatedJson
{
    /// <summary>
    /// Fills the string that stands in for a variable. A private use character, so nobody types it.
    /// </summary>
    public const char Filler = '\uE000';

    private readonly List<string> _covered = [];

    public TemplatedJson(string text)
    {
        Text = text;
        Covered = text.Contains(Filler) ? text : Cover(text);
    }

    public string Text { get; }

    /// <summary>
    /// The text with a string in place of each such variable. Every other character keeps its place.
    /// </summary>
    public string Covered { get; }

    /// <summary>
    /// Puts the variables back into the covered text after its spacing changed.
    /// </summary>
    public string Uncover(string covered)
    {
        var next = 0;
        return _covered.Count == 0 ? covered : StandIn().Replace(covered, _ => _covered[next++]);
    }

    private string Cover(string text)
    {
        var references = VariableReferences.Find(text).ToDictionary(reference => reference.Start);
        if (references.Count == 0)
            return text;

        var result = new StringBuilder(text);
        var at = 0;
        var wordStart = 0;

        while (at < text.Length)
        {
            if (text[at] == '"')
            {
                at = EndOfString(text, at);
            }
            else if (references.ContainsKey(at))
            {
                var end = EndOfWord(text, at, references);
                _covered.Add(text[wordStart..end]);
                result[wordStart] = result[end - 1] = '"';
                for (var i = wordStart + 1; i < end - 1; i++)
                    result[i] = Filler;

                at = end;
            }
            else if (IsWord(text[at]))
            {
                at++;
                continue;
            }
            else
            {
                at++;
            }

            wordStart = at;
        }

        return result.ToString();
    }

    private static int EndOfString(string text, int start)
    {
        for (var i = start + 1; i < text.Length; i++)
        {
            if (text[i] == '\\')
                i++;
            else if (text[i] == '"')
                return i + 1;
            else if (text[i] == '\n')
                return i;
        }

        return text.Length;
    }

    // Variables and bare characters side by side make up one value, as in {{major}}.{{minor}}
    private static int EndOfWord(string text, int start, Dictionary<int, VariableReference> references)
    {
        var end = start;
        while (end < text.Length)
        {
            if (references.TryGetValue(end, out var reference))
                end = reference.End;
            else if (IsWord(text[end]))
                end++;
            else
                break;
        }

        return end;
    }

    private static bool IsWord(char character) => char.IsLetterOrDigit(character) || character is '-' or '+' or '.' or '_';

    [GeneratedRegex("\"\uE000+\"")]
    private static partial Regex StandIn();
}
