using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Siren.Test.Infrastructure;

/// <summary>
/// Shows its content until it is told to remove it, as a page does. DisposeComponents skips what is still rendering.
/// </summary>
internal sealed class Removable : ComponentBase
{
    [Parameter] public RenderFragment? ChildContent { get; set; }

    [Parameter] public bool IsRemoved { get; set; }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        if (!IsRemoved)
            builder.AddContent(0, ChildContent);
    }
}
