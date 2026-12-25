using System.Text;
using Siren.Components.Http.Models;
using Siren.Components.Variables;

namespace Siren.Components.Http.QueryParams;

/// <summary>
/// Reads the query of a URL into rows and writes rows back. Text nobody changed is written exactly as it
/// was, and <c>{{variables}}</c> are never escaped, so they can still be filled in.
/// </summary>
public static class UrlQuery
{
    public static List<QueryParameterModel> Parse(string? url)
    {
        var rows = new List<QueryParameterModel>();
        var (_, query, _) = Split(url);
        var delimiters = MaskReferences(query);

        for (var start = 0; start < query.Length;)
        {
            var end = delimiters.IndexOf('&', start);
            if (end < 0)
                end = query.Length;

            if (end > start)
            {
                var equals = delimiters.IndexOf('=', start, end - start);
                var name = query[start..(equals < 0 ? end : equals)];
                var value = equals < 0 ? null : query[(equals + 1)..end];

                rows.Add(new QueryParameterModel
                {
                    Key = Decode(name),
                    Value = Decode(value ?? ""),
                    WrittenKey = name,
                    WrittenValue = value,
                });
            }

            start = end + 1;
        }

        return rows;
    }

    /// <summary>
    /// The URL with its query replaced by the rows that are switched on.
    /// </summary>
    public static string Write(string? url, IEnumerable<QueryParameterModel> rows)
    {
        var (start, _, fragment) = Split(url);
        var query = string.Join('&', rows.Where(row => row.Enabled && HasName(row)).Select(Write));

        return query.Length == 0 ? start + fragment : $"{start}?{query}{fragment}";
    }

    private static string Write(QueryParameterModel row)
    {
        var name = Unchanged(row.WrittenKey, row.Key) ? row.WrittenKey : Encode(row.Key ?? "");

        // A name on its own, as in ?flag, has no value to write
        if (row.WrittenKey is not null && row.WrittenValue is null && string.IsNullOrEmpty(row.Value))
            return name!;

        var value = Unchanged(row.WrittenValue, row.Value) ? row.WrittenValue : Encode(row.Value ?? "");
        return $"{name}={value}";
    }

    private static bool HasName(QueryParameterModel row)
        => !string.IsNullOrWhiteSpace(row.Key) || Unchanged(row.WrittenKey, row.Key);

    private static bool Unchanged(string? written, string? shown)
        => written is not null && Decode(written) == (shown ?? "");

    private static (string Start, string Query, string Fragment) Split(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return ("", "", "");

        var delimiters = MaskReferences(url);
        var fragment = delimiters.IndexOf('#');
        if (fragment < 0)
            fragment = url.Length;

        var query = delimiters.IndexOf('?', 0, fragment);
        return query < 0
            ? (url[..fragment], "", url[fragment..])
            : (url[..query], url[(query + 1)..fragment], url[fragment..]);
    }

    // The same length with every reference blanked out, since a reference can contain ?, &, = and #
    private static string MaskReferences(string text)
        => VariableReferences.Replace(text, reference => new string('x', reference.Length));

    private static string Decode(string text)
    {
        var decoded = OutsideReferences(text, Uri.UnescapeDataString);

        // An escaped {{name}} is sent as it is, so it must not be shown as a variable
        return VariableReferences.Find(decoded).Count() == VariableReferences.Find(text).Count() ? decoded : text;
    }

    private static string Encode(string text) => OutsideReferences(text, Uri.EscapeDataString);

    private static string OutsideReferences(string text, Func<string, string> convert)
    {
        var result = new StringBuilder();
        var position = 0;

        foreach (var reference in VariableReferences.Find(text))
        {
            result.Append(convert(text[position..reference.Start])).Append(text, reference.Start, reference.Length);
            position = reference.End;
        }

        return result.Append(convert(text[position..])).ToString();
    }
}
