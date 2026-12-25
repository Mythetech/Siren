using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;
using NSubstitute;
using Shouldly;
using Siren.Components.Services;
using Siren.Components.Shared.Notifications;

namespace Siren.Test.Components;

public class DataInUseNoticeTests : TestContext
{
    [Fact(DisplayName = "Tells the user when saved data was in use, and stops once it is gone")]
    public void DataInUse_IsShown()
    {
        var appData = Substitute.For<IAppDataService>();
        Services.AddMudServices();
        Services.AddSingleton(appData);
        var snackbar = Services.GetRequiredService<ISnackbar>();
        RenderComponent<DataInUseNotice>();

        appData.DataInUse += Raise.Event<Action>();
        snackbar.ShownSnackbars.ShouldHaveSingleItem();

        snackbar.Clear();
        DisposeComponents();
        appData.DataInUse += Raise.Event<Action>();
        snackbar.ShownSnackbars.ShouldBeEmpty();
    }
}
