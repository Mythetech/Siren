using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using Mythetech.Framework.Infrastructure.MessageBus;
using NSubstitute;
using Shouldly;
using Siren.Components;
using Siren.Components.Collections;
using Siren.Components.Http;
using Siren.Components.Http.Commands;
using Siren.Components.Http.Models;
using Siren.Components.MockServer;
using Siren.Components.Shared;
using Siren.Test.Infrastructure;

namespace Siren.Test.Components;

public class CollectionsPanelTests : TestContext
{
    private readonly FakeCollectionsService _collections = new();
    private readonly IMessageBus _bus = Substitute.For<IMessageBus>();
    private readonly RequestTabsState _tabs;

    public CollectionsPanelTests()
    {
        Services.AddSingleton<ICollectionsService>(_collections);
        _tabs = this.AddRequestTabs();
        Services.AddSingleton(_bus);
        Services.AddSingleton(Substitute.For<IJsApiService>());
        Services.AddSingleton(new MockServerState(Substitute.For<IMockServerService>()));
        Services.AddLogging();
        JSInterop.Mode = JSRuntimeMode.Loose;
        this.AddMudServicesWithPopover();
    }

    private IRenderedComponent<CollectionsPanel> RenderLoadedPanel()
    {
        var cut = RenderComponent<CollectionsPanel>();
        cut.WaitForAssertion(() => cut.Markup.ShouldNotContain("Loading collections"));
        return cut;
    }

    [Fact(DisplayName = "Adding the first collection shows it")]
    public async Task AddCollection_FromEmptyState_ShowsCollection()
    {
        var cut = RenderLoadedPanel();

        await cut.ClickButtonAsync("Add Collection");

        cut.WaitForAssertion(() => cut.FindComponents<CollectionCard>().Count.ShouldBe(1));
    }

    [Fact(DisplayName = "A collection created elsewhere appears in the open panel")]
    public void CollectionCreatedElsewhere_ShowsCollection()
    {
        var cut = RenderLoadedPanel();

        _collections.CreateCollection("From the menu", null);

        cut.WaitForAssertion(() => cut.FindComponents<CollectionCard>().Count.ShouldBe(1));
    }

    [Fact(DisplayName = "Importing an OpenAPI spec from the panel adds one collection")]
    public async Task OpenApiImport_Saved_AddsOneCollection()
    {
        _collections.OpenApiImportResult = Collection.Create("petstore",
        [
            new HttpRequest { Method = HttpMethod.Get, RequestUri = "https://petstore.example/pets" }
        ]);
        var dialogs = RenderComponent<MudDialogProvider>();
        var cut = RenderLoadedPanel();

        var importButton = cut.FindComponents<SirenIconButton>().Single(b => b.Instance.Tooltip == "OpenApi Url Import");
        var prompt = importButton.Find("button").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.HasOpenDialog().ShouldBeTrue());
        dialogs.Find("input").Change("https://petstore.example/openapi.json");
        await dialogs.ClickButtonAsync("Import");
        dialogs.WaitForAssertion(() => dialogs.FindButton("Save").ShouldNotBeNull());
        await dialogs.ClickButtonAsync("Save");
        await prompt;

        _collections.GetCollections().Count.ShouldBe(1);
        cut.WaitForAssertion(() => cut.FindComponents<CollectionCard>().Count.ShouldBe(1));
        Services.GetRequiredService<ISnackbar>().ShownSnackbars.Count().ShouldBe(1);
    }

    [Fact(DisplayName = "Adding the current request adds the body as it is typed now, from the tab it was asked for in")]
    public async Task AddCurrentRequest_CommitsTheBodyFirst()
    {
        var collection = _collections.CreateCollection("Shop", null);
        var typed = _tabs.Active;
        _bus.PublishAsync(Arg.Any<CommitRequestEdits>()).Returns(Task.CompletedTask).AndDoes(_ =>
        {
            (collection.Requests ?? []).ShouldBeEmpty();
            _tabs.SetRawBody(typed.Id, typed.Request!, "typed");
            _tabs.OpenNew();
        });
        var cut = RenderLoadedPanel();
        await cut.InvokeAsync(() => cut.FindComponent<CollectionCard>().Instance.CollectionCardClicked.InvokeAsync(collection));

        var details = cut.FindComponent<CollectionsDetailPanel>();
        await cut.InvokeAsync(() => details.Instance.AddActiveRequestToCollection.InvokeAsync(collection.Id));

        collection.Requests.ShouldNotBeNull().ShouldHaveSingleItem().RawBody.ShouldBe("typed");
    }

    private async Task<IRenderedComponent<CollectionsDetailPanel>> OpenDetailsAsync(IRenderedComponent<CollectionsPanel> cut, Collection collection)
    {
        await cut.InvokeAsync(() => cut.FindComponent<CollectionCard>().Instance.CollectionCardClicked.InvokeAsync(collection));
        return cut.FindComponent<CollectionsDetailPanel>();
    }

    [Fact(DisplayName = "A request added to a collection stays as it was when its tab changes, and adding it again adds a second one")]
    public async Task AddCurrentRequest_AddsACopy()
    {
        var collection = _collections.CreateCollection("Shop", null);
        _tabs.Active.Request!.RequestUri = "https://shop.example/first";
        var cut = RenderLoadedPanel();
        var details = await OpenDetailsAsync(cut, collection);

        await cut.InvokeAsync(() => details.Instance.AddActiveRequestToCollection.InvokeAsync(collection.Id));
        _tabs.Active.Request!.RequestUri = "https://shop.example/second";
        await cut.InvokeAsync(() => details.Instance.AddActiveRequestToCollection.InvokeAsync(collection.Id));

        var saved = collection.Requests.ShouldNotBeNull();
        saved.Select(r => r.RequestUri).ShouldBe(["https://shop.example/first", "https://shop.example/second"]);
        saved.Select(r => r.Id).ShouldBeUnique();
    }

    [Theory(DisplayName = "Deleting one of two saved requests that share an id leaves the other")]
    [InlineData(0)]
    [InlineData(1)]
    public async Task DeleteRequest_WithASharedId_RemovesOnlyThatOne(int index)
    {
        var id = Guid.NewGuid();
        HttpRequest[] pair =
        [
            new() { Id = id, Method = HttpMethod.Get, RequestUri = "https://shop.example/first" },
            new() { Id = id, Method = HttpMethod.Get, RequestUri = "https://shop.example/second" },
        ];
        var collection = _collections.CreateCollection("Shop", pair);
        var cut = RenderLoadedPanel();
        var details = await OpenDetailsAsync(cut, collection);

        await cut.InvokeAsync(() => details.Instance.DeleteRequested.InvokeAsync(new(collection.Id, pair[index])));

        collection.Requests.ShouldNotBeNull().ShouldHaveSingleItem().ShouldBeSameAs(pair[1 - index]);
    }

    [Fact(DisplayName = "A closed panel stops listening for collection changes")]
    public void Dispose_Unsubscribes()
    {
        RenderLoadedPanel();
        _collections.SubscriberCount.ShouldBe(1);

        DisposeComponents();

        _collections.SubscriberCount.ShouldBe(0);
    }
}
