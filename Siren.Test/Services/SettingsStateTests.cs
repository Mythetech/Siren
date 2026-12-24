using Mythetech.Editor;
using Mythetech.Framework.Infrastructure.Settings;
using NSubstitute;
using Shouldly;
using Siren.Components.Http;
using Siren.Components.Settings;

namespace Siren.Test.Services;

public class SettingsStateTests
{
    [Fact(DisplayName = "Choosing a comparison layout saves it once")]
    public async Task ComparisonLayout_IsSavedOnce()
    {
        var provider = Substitute.For<ISettingsProvider>();
        var response = new ResponseSettings();
        provider.GetSettings<ResponseSettings>().Returns(response);
        var settings = new SettingsState(provider);
        settings.ComparisonLayout.ShouldBe(DiffLayout.Unified);

        await settings.SetComparisonLayoutAsync(DiffLayout.SideBySide);
        await settings.SetComparisonLayoutAsync(DiffLayout.SideBySide);

        response.ComparisonLayout.ShouldBe(DiffLayout.SideBySide);
        response.IsDirty.ShouldBeTrue();
        await provider.Received(1).NotifySettingsChangedAsync(response);
    }
}
