using Siren.Components.Http.Models;

namespace Siren.Components.Http;

/// <summary>
/// Owns which view of a response the response panel shows, so a view can be asked for while the panel is not rendered.
/// </summary>
public class ResponsePanelState
{
    public ResponsePanelViewType View { get; private set; } = ResponsePanelViewType.Body;

    public event Action? ViewChanged;

    public void Show(ResponsePanelViewType view)
    {
        if (View == view)
            return;

        View = view;
        ViewChanged?.Invoke();
    }
}
