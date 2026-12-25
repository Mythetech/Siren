using System.Globalization;
using System.Text.RegularExpressions;

namespace Siren.Collections;

/// <summary>
/// How a spec writes its times. The OpenAPI library keeps only the time itself, in this computer's zone when the spec
/// names none.
/// </summary>
public sealed partial class SpecTimes
{
    private const string Format = "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK";

    private readonly Dictionary<(DateTime Time, TimeSpan Offset), string> _written = [];

    public SpecTimes(string spec)
    {
        foreach (Match match in Written().Matches(spec))
        {
            if (DateTimeOffset.TryParse(match.Value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
                _written.TryAdd((time.DateTime, time.Offset), match.Value);
        }
    }

    public string Text(DateTimeOffset time)
    {
        if (_written.TryGetValue((time.DateTime, time.Offset), out var text))
            return text;

        return time.Offset == TimeSpan.Zero
            ? time.UtcDateTime.ToString(Format, CultureInfo.InvariantCulture)
            : time.ToString(Format, CultureInfo.InvariantCulture);
    }

    // Nothing may follow that could be more of the time, such as an escaped plus sign
    [GeneratedRegex(@"\d{4}-\d\d-\d\d[Tt ]\d\d:\d\d(:\d\d(\.\d+)?)?([Zz]|[+-]\d\d:?\d\d)?(?![\w\\:.+-])")]
    private static partial Regex Written();
}
