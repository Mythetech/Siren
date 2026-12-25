using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;
using Shouldly;
using Siren.Components;
using Siren.Components.Http.Models;
using Siren.Components.Http.QueryParams;
using Siren.Test.Infrastructure;

namespace Siren.Test.Components;

public class QueryParamsEditorTests : TestContext
{
    public QueryParamsEditorTests()
    {
        Services.AddSingleton(Substitute.For<IJsApiService>());
        JSInterop.Mode = JSRuntimeMode.Loose;
        this.AddMudServicesWithPopover();
    }

    [Fact(DisplayName = "Editing a query row keeps the variables in the rest of the query")]
    public async Task EditedRow_KeepsVariables()
    {
        string? written = null;
        var cut = RenderComponent<QueryParamsEditor>(parameters => parameters
            .Add(editor => editor.RequestUri, "https://api.example/items?key={{apiKey}}&q=a+b&page=1")
            .Add(editor => editor.RequestUriChanged, uri => written = uri));
        var grid = cut.FindComponent<MudDataGrid<QueryParameterModel>>().Instance;
        var page = grid.Items!.Single(row => row.Key == "page");

        page.Value = "2";
        await cut.InvokeAsync(() => grid.CommittedItemChanges!.Invoke(page));

        written.ShouldBe("https://api.example/items?key={{apiKey}}&q=a+b&page=2");
    }
}
