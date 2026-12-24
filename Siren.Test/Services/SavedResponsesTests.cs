using NSubstitute;
using Shouldly;
using Siren.Components.History;
using Siren.Components.Http.Comparison;
using Siren.Components.Http.Models;

namespace Siren.Test.Services;

public class SavedResponsesTests
{
    private const string Uri = "https://api.example.com/users";
    private static readonly DateTimeOffset Noon = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly IHistoryService _history = Substitute.For<IHistoryService>();

    private static HistoryRecord Record(int minutes, string uri = Uri, string method = "GET", RequestResult? response = null) => new()
    {
        Timestamp = Noon.AddMinutes(minutes),
        RequestUri = uri,
        HttpMethod = new HttpMethod(method),
        Response = response ?? new RequestResult(),
    };

    private static SirenNetworkRequest Tab(string uri = Uri) => new()
    {
        Request = new HttpRequest { RequestUri = uri, Method = HttpMethod.Get },
    };

    private async Task<int[]> MinutesAsync(SirenNetworkRequest tab, params HistoryRecord[] records)
    {
        _history.GetHistory().Returns([.. records]);
        var saved = await new SavedResponses(_history).ForAsync(tab);
        return [.. saved.Select(response => (int)(response.Origin!.ReceivedAt - Noon).TotalMinutes)];
    }

    [Fact(DisplayName = "Responses to the same method and address are listed newest first, whatever their query")]
    public async Task SameRequest_NewestFirst() =>
        (await MinutesAsync(Tab(Uri + "?page=1"),
            Record(1), Record(3, Uri + "?page=2"), Record(2, Uri + "#top"),
            Record(4, Uri + "/1"), Record(5, method: "POST"))).ShouldBe([3, 2, 1]);

    [Fact(DisplayName = "Records saved without a response are left out")]
    public async Task WithoutResponse_IsLeftOut()
    {
        var unsaved = Record(1);
        unsaved.Response = null;

        (await MinutesAsync(Tab(), unsaved, Record(2))).ShouldBe([2]);
    }

    [Fact(DisplayName = "The tab's response and the one before it are left out")]
    public async Task ShownResponses_AreLeftOut()
    {
        var (previous, current) = (new RequestResult(), new RequestResult());
        var tab = Tab();
        tab.Previous = new ReceivedResponse(previous, null);
        tab.Response = current;

        (await MinutesAsync(tab, Record(1), Record(2, response: previous), Record(3, response: current))).ShouldBe([1]);
    }

    [Fact(DisplayName = "A response loaded from history is not offered to compare with itself")]
    public async Task LoadedFromHistory_IsLeftOut()
    {
        var loaded = Record(2);
        var tab = Tab();
        tab.Response = loaded.Response!.Copy();
        tab.Origin = ReceivedResponse.From(loaded)!.Origin;

        (await MinutesAsync(tab, Record(1), loaded)).ShouldBe([1]);
    }

    [Fact(DisplayName = "The request that was sent is matched, not the one typed since")]
    public async Task SentRequest_IsMatched()
    {
        var tab = Tab("{{host}}/users");
        tab.Response = new RequestResult();
        tab.Origin = new ResponseOrigin("GET", Uri, Noon);

        (await MinutesAsync(tab, Record(1))).ShouldBe([1]);
    }

    [Fact(DisplayName = "Only the newest twenty are listed")]
    public async Task OnlyNewestTwenty() =>
        (await MinutesAsync(Tab(), [.. Enumerable.Range(1, 30).Select(minutes => Record(minutes))]))
            .ShouldBe(Enumerable.Range(11, 20).Reverse());

    [Fact(DisplayName = "A tab with no address has nothing saved")]
    public async Task NoAddress_HasNothing() => (await MinutesAsync(Tab(""), Record(1, ""))).ShouldBeEmpty();
}
