using System;
using Bunit;
using FluentAssertions;
using FluentAssertions.Common;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;
using NSubstitute;
using Siren.Components;
using Siren.Components.History;
using Siren.Components.Http;
using Siren.Components.Http.Comparison;
using Siren.Components.MockServer;
using Siren.Components.Http.Models;
using Siren.Components.Shared;
using Siren.Components.Theme;
using Siren.Test.Infrastructure;

namespace Siren.Test.Components
{
    public class HistoryPanelTests : TestContext
    {
        private IHistoryService _historyService;
        private readonly RequestTabsState _tabs;
        private readonly ResponsePanelState _responsePanel = new();

        public HistoryPanelTests()
        {
            _historyService = Substitute.For<IHistoryService>();
            _tabs = this.AddRequestTabs();
            Services.AddSingleton(_responsePanel);
            Services.AddSingleton(_historyService);
            Services.AddSingleton(Substitute.For<IMockServerService>());
            Services.AddSingleton<MockServerState>();
            Services.AddMudServices();
            Services.AddLogging();
            JSInterop.Mode = JSRuntimeMode.Loose;
            JSInterop.SetupVoid("mudPopover.initialize", _ => true);
            JSInterop.Setup<int>("mudpopoverHelper.countProviders");
            JSInterop.SetupVoid("mudPopover.connect", _ => true);
            JSInterop.SetupVoid("mudKeyInterceptor.connect", _ => true);
            JSInterop.SetupVoid("mudElementRef.addOnBlurEvent", _ => true);
            JSInterop.SetupVoid("mudElementRef.addOnBlurEvent", _ => true);

            var popover = RenderComponent<MudPopoverProvider>();
        }

        [Theory(DisplayName = "Shows a problem reading the history only when there is one")]
        [InlineData("The history can't be read", 1)]
        [InlineData(null, 0)]
        public void ReadProblem_IsShown(string? problem, int alerts)
        {
            _historyService.GetHistory().Returns([]);
            _historyService.ReadProblem.Returns(problem);

            var cut = RenderComponent<HistoryPanel>();

            cut.WaitForAssertion(() => cut.FindComponents<MudTable<HistoryRecord>>().Should().ContainSingle());
            cut.FindComponents<MudAlert>().Should().HaveCount(alerts);
        }

        [Fact(DisplayName = "Determines when a history record has data")]
        public void HasHistoryData_ReturnsTrue_WhenHistoryRecordHasData()
        {
            // Arrange
            var historyRecord = new HistoryRecord
            {
                RequestUri = "http://example.com",
                Request = new HttpRequest(),
                Response = new RequestResult()
            };


            _historyService.GetHistory().Returns(new List<HistoryRecord>());

            var cut = RenderComponent<HistoryPanel>();

            // Act
            var result = cut.Instance.HasHistoryData(historyRecord);

            // Assert
            result.Should().BeTrue();
        }

        [Fact(DisplayName = "Determines when a history record has no data")]
        public void HasHistoryData_ReturnsFalse_WhenHistoryRecordHasNoData()
        {
            // Arrange
            var historyRecord = new HistoryRecord
            {
                RequestUri = null,
                Request = null,
                Response = null
            };

            _historyService.GetHistory().Returns(new List<HistoryRecord>());

            var cut = RenderComponent<HistoryPanel>();

            // Act
            var result = cut.Instance.HasHistoryData(historyRecord);

            // Assert
            result.Should().BeFalse();
        }

        private static HistoryRecord SavedRecord(RequestResult? response) => new()
        {
            RequestUri = "https://api.example.com/users",
            Request = new HttpRequest(),
            Response = response,
            Timestamp = DateTimeOffset.UtcNow.AddMinutes(-5),
        };

        // Renders the row on its own, since bUnit 1 cannot answer .NET 11's Virtualize, which draws the table's rows
        private IRenderedComponent<SirenIconButton> RowButton(HistoryRecord record, string icon)
        {
            _historyService.GetHistory().Returns(new List<HistoryRecord>());
            var cut = RenderComponent<HistoryPanel>();
            cut.WaitForState(() => cut.HasComponent<MudTable<HistoryRecord>>(), TimeSpan.FromSeconds(10));
            var row = Render(cut.FindComponent<MudTable<HistoryRecord>>().Instance.RowTemplate!(record));
            return row.FindComponents<SirenIconButton>().Single(b => b.Instance.Icon == icon);
        }

        [Theory(DisplayName = "Comparing a history entry shows it against the active tab's response, on the requests page")]
        [InlineData("mock-server", "")]
        [InlineData("index", "index")]
        public async Task Compare_ShowsTheEntryAgainstTheActiveTab(string page, string expected)
        {
            var navigation = Services.GetRequiredService<NavigationManager>();
            navigation.NavigateTo(page);
            var record = SavedRecord(new RequestResult());

            await RowButton(record, SirenIcons.Compare).Find("button").ClickAsync(new());

            _tabs.Active.Baseline.Should().Be(ReceivedResponse.From(record));
            _responsePanel.View.Should().Be(ResponsePanelViewType.Compare);
            navigation.ToBaseRelativePath(navigation.Uri).Should().Be(expected);
        }

        [Fact(DisplayName = "A history entry saved without its response cannot be compared")]
        public void Compare_WithoutResponse_IsDisabled()
        {
            RowButton(SavedRecord(null), SirenIcons.Compare).Instance.Disabled.Should().BeTrue();
        }

        [Fact(DisplayName = "A loaded history entry keeps when its response came")]
        public async Task Load_KeepsTheOrigin()
        {
            var record = SavedRecord(new RequestResult());

            await RowButton(record, SirenIcons.LoadNewTab).Find("button").ClickAsync(new());

            _tabs.Active.Origin.Should().Be(new ResponseOrigin("GET", record.RequestUri, record.Timestamp));
        }

        [Fact(DisplayName = "Deleting history from the panel deletes it exactly once")]
        public async Task DeleteHistory_Confirmed_DeletesOnce()
        {
            _historyService.GetHistory().Returns(new List<HistoryRecord>());
            var dialogs = RenderComponent<MudDialogProvider>();
            var cut = RenderComponent<HistoryPanel>();
            cut.WaitForAssertion(() => cut.FindComponents<SirenIconButton>().Should().NotBeEmpty());

            var deleteButton = cut.FindComponents<SirenIconButton>().Single(b => b.Instance.Tooltip == "Delete History");
            var prompt = deleteButton.Find("button").ClickAsync(new());
            dialogs.WaitForAssertion(() => dialogs.HasOpenDialog().Should().BeTrue());
            await dialogs.ClickButtonAsync("Delete");
            await prompt;

            _historyService.Received(1).DeleteAllHistoryRecords();
            Services.GetRequiredService<ISnackbar>().ShownSnackbars.Should().ContainSingle();
        }
    }
}

