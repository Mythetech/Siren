using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;
using Shouldly;
using Siren.Components.Http;
using Siren.Components.RequestContextPanel.Authentication;
using Siren.Components.Services;
using Siren.Components.Variables;
using Siren.Test.Infrastructure;

namespace Siren.Test.Components;

public class RequestPreviewDialogTests : TestContext
{
    private const string Dev = "Dev";
    private const string Mask = "********";

    public RequestPreviewDialogTests()
    {
        var variables = Substitute.For<IVariableService>();
        variables.GetVariables().Returns(
        [
            Variable.Create("token", "from-variable", group: Dev),
            Variable.Create("header", "X-Tenant-Key", group: Dev),
        ]);
        Services.AddSingleton<IVariableSubstitutionService>(new VariableSubstitutionService(variables, []));
        Services.AddLogging();
        JSInterop.Mode = JSRuntimeMode.Loose;
        this.AddMudServicesWithPopover();
    }

    private async Task<IRenderedComponent<MudDialogProvider>> OpenAsync(
        AuthenticationType type, Dictionary<string, string> auth, params KeyValuePair<string, string>[] headers)
    {
        var provider = RenderComponent<MudDialogProvider>();
        var parameters = new DialogParameters
        {
            { nameof(RequestPreviewDialog.Environment), Dev },
            { nameof(RequestPreviewDialog.Url), "https://api.example" },
            { nameof(RequestPreviewDialog.Headers), headers.ToList() },
            { nameof(RequestPreviewDialog.AuthType), type },
            { nameof(RequestPreviewDialog.AuthParams), auth },
        };
        await provider.InvokeAsync(() => Services.GetRequiredService<IDialogService>()
            .ShowAsync<RequestPreviewDialog>("Preview", parameters));
        provider.WaitForAssertion(() => provider.Markup.ShouldContain("https://api.example"));
        return provider;
    }

    private static Task ShowSecretsAsync(IRenderedComponent<MudDialogProvider> provider)
        => provider.Find("input[type=checkbox]").ChangeAsync(new() { Value = true });

    private static IReadOnlyList<(string Name, string Value)> HeaderRows(IRenderedComponent<MudDialogProvider> provider)
        => provider.FindAll("tr").Select(row => (row.Children[0].TextContent.Trim(), row.Children[1].TextContent.Trim())).ToList();

    [Fact(DisplayName = "An API key is previewed under the name it is sent with, hidden until secrets are shown")]
    public async Task ApiKey_IsPreviewedAsSent()
    {
        var provider = await OpenAsync(AuthenticationType.ApiKey, new() { ["apiKeyName"] = "{{header}}", ["apiKeyValue"] = "{{token}}" });

        HeaderRows(provider).ShouldBe([("X-Tenant-Key", Mask)]);
        provider.Markup.ShouldNotContain("from-variable");

        await ShowSecretsAsync(provider);
        provider.WaitForAssertion(() => HeaderRows(provider).ShouldBe([("X-Tenant-Key", "from-variable")]));
    }

    [Fact(DisplayName = "A bearer token is previewed with its variables filled in, hidden until secrets are shown")]
    public async Task Bearer_IsPreviewedAsSent()
    {
        var provider = await OpenAsync(AuthenticationType.Bearer, new() { ["token"] = "{{token}}" });

        HeaderRows(provider).ShouldBe([("Authorization", Mask)]);
        provider.Markup.ShouldNotContain("from-variable");

        await ShowSecretsAsync(provider);
        provider.WaitForAssertion(() => HeaderRows(provider).ShouldBe([("Authorization", "Bearer from-variable")]));
    }

    [Fact(DisplayName = "Basic auth is previewed with its variables filled in, hidden until secrets are shown")]
    public async Task Basic_IsPreviewedAsSent()
    {
        var encoded = Convert.ToBase64String("ada:from-variable"u8);
        var provider = await OpenAsync(AuthenticationType.Basic, new() { ["username"] = "ada", ["password"] = "{{token}}" });

        HeaderRows(provider).ShouldBe([("Authorization", Mask)]);
        provider.Markup.ShouldNotContain(encoded);

        await ShowSecretsAsync(provider);
        provider.WaitForAssertion(() => HeaderRows(provider).ShouldBe([("Authorization", $"Basic {encoded}")]));
    }

    [Fact(DisplayName = "What was entered for another kind of authentication does not change the preview")]
    public async Task OtherKind_IsIgnored()
    {
        var provider = await OpenAsync(AuthenticationType.Basic,
            new() { ["token"] = "{{$uuid}}", ["username"] = "ada", ["password"] = "pw" });

        HeaderRows(provider).ShouldBe([("Authorization", Mask)]);
    }

    [Theory(DisplayName = "A value made at send time is previewed as pending")]
    [InlineData("{{$uuid}}", "Bearer {{pending}}", "Bearer {{pending}}")]
    [InlineData("key-{{$uuid}}", Mask, "Bearer key-{{pending}}")]
    public async Task DynamicToken_IsPending(string token, string hidden, string shown)
    {
        var provider = await OpenAsync(AuthenticationType.Bearer, new() { ["token"] = token });

        HeaderRows(provider).ShouldBe([("Authorization", hidden)]);

        await ShowSecretsAsync(provider);
        provider.WaitForAssertion(() => HeaderRows(provider).ShouldBe([("Authorization", shown)]));
    }

    [Fact(DisplayName = "The Authorization header that authentication replaces is not previewed")]
    public async Task TypedAuthorization_IsReplaced()
    {
        var provider = await OpenAsync(AuthenticationType.Bearer, new() { ["token"] = "{{token}}" },
            new("authorization", "typed"), new("X-Kept", "yes"));

        HeaderRows(provider).ShouldBe([("Authorization", Mask), ("X-Kept", "yes")]);
    }
}
