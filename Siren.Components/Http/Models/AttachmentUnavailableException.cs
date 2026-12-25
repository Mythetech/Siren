namespace Siren.Components.Http.Models;

/// <summary>
/// Thrown when a request's attached file has no contents to send.
/// </summary>
public sealed class AttachmentUnavailableException(string fileName)
    : Exception("The contents of an attached file are missing")
{
    public string FileName { get; } = fileName;
}
