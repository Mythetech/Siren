using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Siren.Test.Infrastructure;

/// <summary>
/// Content that throws while it renders, for as long as its fault is on.
/// </summary>
internal sealed class Fragile : ComponentBase
{
    public const string Content = "The content";

    public const string ExceptionText = "Cannot open the file at a private path";

    [Parameter, EditorRequired]
    public Fault Fault { get; set; } = default!;

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        if (Fault.On)
            throw new InvalidOperationException(ExceptionText);

        builder.AddContent(0, Content);
    }

    /// <summary>
    /// The content as a fragment, for a component that takes child content.
    /// </summary>
    public static RenderFragment With(Fault fault) => builder =>
    {
        builder.OpenComponent<Fragile>(0);
        builder.AddComponentParameter(1, nameof(Fault), fault);
        builder.CloseComponent();
    };
}

internal sealed class Fault
{
    public bool On { get; set; } = true;
}

/// <summary>
/// Stands in for a component of the app that throws while it renders.
/// </summary>
internal sealed class AlwaysThrows : ComponentBase
{
    [Parameter(CaptureUnmatchedValues = true)]
    public IReadOnlyDictionary<string, object>? Parameters { get; set; }

    protected override void BuildRenderTree(RenderTreeBuilder builder) =>
        throw new InvalidOperationException(Fragile.ExceptionText);
}
