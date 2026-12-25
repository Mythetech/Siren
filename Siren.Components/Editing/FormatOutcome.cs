namespace Siren.Components.Editing;

public enum FormatOutcome
{
    /// <summary>The text is laid out now, or was already.</summary>
    Formatted,

    /// <summary>It is JSON with an error in it, so it is left as it was.</summary>
    HasErrors,

    /// <summary>It is in a language that is not formatted.</summary>
    NotSupported
}
