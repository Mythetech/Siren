using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Siren.Components.History;
using Siren.Components.Http;
using Siren.Components.Http.Models;
using Siren.Components.RequestContextPanel.Authentication;
using Siren.Components.Services;
using Siren.Components.Settings;
using Siren.Components.Variables;
using Siren.Test.Infrastructure;

namespace Siren.Test.Integration.HttpSendPath;

/// <summary>
/// The real path from a tab's request to the wire, with one set of cookies and one authentication state.
/// </summary>
internal sealed class SendServices
{
    private readonly ServiceProvider _services;

    public SendServices()
    {
        var variables = Substitute.For<IVariableService>();
        variables.GetVariables().Returns([]);

        _services = new ServiceCollection()
            .AddLogging()
            .AddHttpClient()
            .AddSingleton(variables)
            .AddSingleton(Substitute.For<IHistoryService>())
            .AddSingleton(TestState.Settings())
            .AddSingleton<IVariableSubstitutionService, VariableSubstitutionService>()
            .AddSingleton<ICookieService, CookieService>()
            .AddSingleton<RequestAuthenticationState>()
            .AddSingleton<IRequestComposer, RequestComposer>()
            .AddSingleton<IHttpRequestClient, HttpRequestClient>()
            .BuildServiceProvider();
    }

    public ICookieService Cookies => _services.GetRequiredService<ICookieService>();

    public RequestAuthenticationState Authentication => _services.GetRequiredService<RequestAuthenticationState>();

    public SettingsState Settings => _services.GetRequiredService<SettingsState>();

    public async Task<RequestResult> SendAsync(HttpRequest template)
    {
        var composed = await _services.GetRequiredService<IRequestComposer>().ComposeAsync(template, null);
        return await _services.GetRequiredService<IHttpRequestClient>().SendHttpRequestAsync(composed.Request, CancellationToken.None);
    }
}
