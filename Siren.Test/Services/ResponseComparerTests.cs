using System.Net;
using Mythetech.Editor;
using Shouldly;
using Siren.Components.Http.Comparison;
using Siren.Components.Http.Models;

namespace Siren.Test.Services;

public class ResponseComparerTests
{
    private readonly ResponseComparer _comparer = new();

    private static RequestResult Response(string body, HttpStatusCode status = HttpStatusCode.OK, params (string Name, string Value)[] headers) => new()
    {
        HttpStatusCode = status,
        StatusCode = (int)status,
        ResponseText = body,
        Headers = headers.ToDictionary(h => h.Name, h => h.Value),
    };

    private async Task<ComparedText> BodiesAsync(string original, string modified) =>
        (await _comparer.CompareAsync(Response(original), Response(modified))).Body;

    [Fact(DisplayName = "JSON bodies are indented before they are compared")]
    public async Task Json_IsIndented()
    {
        var body = await BodiesAsync("""{"id":1,"name":"a"}""", """{ "id": 1, "name": "b" }""");

        body.Kind.ShouldBe(ComparedTextKind.Different);
        body.Language.ShouldBe(EditorLanguage.Json);
        body.Original.ShouldBe("{\n  \"id\": 1,\n  \"name\": \"a\"\n}");
        body.Modified.ShouldBe("{\n  \"id\": 1,\n  \"name\": \"b\"\n}");
    }

    [Fact(DisplayName = "The newer JSON keeps its key order and the older one follows it")]
    public async Task Json_OlderFollowsNewerKeyOrder()
    {
        var body = await BodiesAsync("""{"id":1,"name":"a"}""", """{"name":"b","id":1}""");

        body.Original.ShouldBe("{\n  \"name\": \"a\",\n  \"id\": 1\n}");
        body.Modified.ShouldBe("{\n  \"name\": \"b\",\n  \"id\": 1\n}");
    }

    [Theory(DisplayName = "JSON that differs only in how it is written is the same JSON")]
    [InlineData("""{"id":1,"name":"a"}""", """{ "id": 1, "name": "a" }""")]
    [InlineData("""{"id":1,"name":"a"}""", """{"name":"a","id":1}""")]
    [InlineData("""{"name":"é"}""", """{"name":"\u00e9"}""")]
    public async Task Json_SameContent(string original, string modified) =>
        (await BodiesAsync(original, modified)).Kind.ShouldBe(ComparedTextKind.SameJson);

    [Fact(DisplayName = "A list in another order has changed")]
    public async Task Json_ListOrderMatters() =>
        (await BodiesAsync("[1,2]", "[2,1]")).Kind.ShouldBe(ComparedTextKind.Different);

    [Fact(DisplayName = "JSON with text .NET cannot decode is compared as it was received")]
    public async Task Json_UndecodableText_IsComparedAsReceived()
    {
        var body = await BodiesAsync("""{"a":"\ud800"}""", """{"a":"b"}""");

        body.Kind.ShouldBe(ComparedTextKind.Different);
        body.Original.ShouldBe("""{"a":"\ud800"}""");
        body.Modified.ShouldBe("""{"a":"b"}""");
    }

    [Theory(DisplayName = "Bodies that are the same say so")]
    [InlineData("""{"id":1}""", ComparedTextKind.Identical)]
    [InlineData("plain", ComparedTextKind.Identical)]
    [InlineData("", ComparedTextKind.Empty)]
    [InlineData("The caf\uFFFD is open", ComparedTextKind.IdenticalAsRead)]
    [InlineData("PNG\0\0data", ComparedTextKind.IdenticalBinary)]
    public async Task SameBodies(string text, ComparedTextKind expected) =>
        (await BodiesAsync(text, new string(text))).Kind.ShouldBe(expected);

    [Fact(DisplayName = "Text that differs only in its line endings says so")]
    public async Task LineEndings_OnlyDifference() =>
        (await BodiesAsync("a\r\nb\r\n", "a\nb\n")).Kind.ShouldBe(ComparedTextKind.SameLines);

    [Theory(DisplayName = "Other bodies are compared as received, highlighted when both are the same kind")]
    [InlineData("plain a", "plain b", EditorLanguage.PlainText)]
    [InlineData("<!DOCTYPE html><p>a</p>", "\n<html><p>b</p></html>", EditorLanguage.Html)]
    [InlineData("<?xml version=\"1.0\"?><a/>", "<?xml version=\"1.0\"?><b/>", EditorLanguage.Xml)]
    [InlineData("<html></html>", "plain", EditorLanguage.PlainText)]
    [InlineData("", "<html></html>", EditorLanguage.Html)]
    public async Task OtherText_IsComparedAsReceived(string original, string modified, EditorLanguage language) =>
        (await BodiesAsync(original, modified)).ShouldBe(new ComparedText(ComparedTextKind.Different, original, modified, language));

    [Fact(DisplayName = "JSON that arrives after an empty response is all new")]
    public async Task EmptyThenJson()
    {
        var body = await BodiesAsync("", """{"id":1}""");

        body.ShouldBe(new ComparedText(ComparedTextKind.Different, "", "{\n  \"id\": 1\n}", EditorLanguage.Json));
    }

    [Fact(DisplayName = "JSON is still indented beside a body that is not JSON")]
    public async Task JsonBesideText()
    {
        var body = await BodiesAsync("""{"id":1}""", "Bad gateway");

        body.ShouldBe(new ComparedText(ComparedTextKind.Different, "{\n  \"id\": 1\n}", "Bad gateway"));
    }

    [Theory(DisplayName = "A binary body on either side is not shown as text")]
    [InlineData("PNG\0\0a", "PNG\0\0b")]
    [InlineData("text", "PNG\0\0b")]
    [InlineData("\uFFFD\uFFFD\uFFFD\uFFFDJFIF", "text")]
    public async Task Binary(string original, string modified) =>
        (await BodiesAsync(original, modified)).ShouldBe(new ComparedText(ComparedTextKind.Binary));

    [Fact(DisplayName = "Text with a few characters that did not decode is still text")]
    public async Task FewReplacementCharacters_IsText() =>
        (await BodiesAsync("The caf\uFFFD is open on Mondays", "The caf\uFFFD is closed on Mondays")).Kind.ShouldBe(ComparedTextKind.Different);

    [Fact(DisplayName = "A body past the limit is too large to compare, unless both are the same")]
    public async Task TooLarge()
    {
        var large = new string('a', ResponseComparer.MaxLength + 1);

        (await BodiesAsync(large, "a")).ShouldBe(new ComparedText(ComparedTextKind.TooLarge));
        (await BodiesAsync("a", large)).ShouldBe(new ComparedText(ComparedTextKind.TooLarge));
        (await BodiesAsync(large, new string(large))).Kind.ShouldBe(ComparedTextKind.Identical);
        (await BodiesAsync(large[1..], "a")).Kind.ShouldBe(ComparedTextKind.Different);
    }

    [Fact(DisplayName = "JSON that is short but far too long once indented is too large to compare")]
    public async Task TooLarge_OnceIndented()
    {
        static string Nested(int last) =>
            $"{new string('[', 60)}{string.Join(',', Enumerable.Repeat(1, 200_000))},{last}{new string(']', 60)}";

        (await BodiesAsync(Nested(1), Nested(2))).ShouldBe(new ComparedText(ComparedTextKind.TooLarge));
    }

    [Fact(DisplayName = "Headers are compared by name, under the status")]
    public async Task Headers_AreSortedUnderTheStatus()
    {
        var headers = (await _comparer.CompareAsync(
            Response("", HttpStatusCode.OK, ("Server", "x"), ("date", "Mon"), ("Age", "1")),
            Response("", HttpStatusCode.NotFound, ("Age", "2"), ("Server", "x")))).Headers;

        headers.ShouldBe(new ComparedText(ComparedTextKind.Different,
            "Status: 200\nAge: 1\ndate: Mon\nServer: x", "Status: 404\nAge: 2\nServer: x"));
    }

    [Fact(DisplayName = "Every value of every header is compared when both responses have them")]
    public async Task Headers_AllValues()
    {
        static RequestResult WithCookies(string second) => new()
        {
            HttpStatusCode = HttpStatusCode.OK,
            Headers = new() { ["Set-Cookie"] = "a=1" },
            AllHeaders = new() { ["Set-Cookie"] = ["a=1", second], ["Content-Type"] = ["text/plain"] },
        };

        (await _comparer.CompareAsync(WithCookies("b=1"), WithCookies("b=2"))).Headers.ShouldBe(new ComparedText(ComparedTextKind.Different,
            "Status: 200\nContent-Type: text/plain\nSet-Cookie: a=1\nSet-Cookie: b=1",
            "Status: 200\nContent-Type: text/plain\nSet-Cookie: a=1\nSet-Cookie: b=2"));
    }

    [Fact(DisplayName = "A response saved without all its headers is compared by the ones both have")]
    public async Task Headers_OneSideWithoutAllValues()
    {
        var saved = Response("", HttpStatusCode.OK, ("Server", "x"));
        var received = Response("", HttpStatusCode.OK, ("Server", "x"));
        received.AllHeaders = new() { ["Server"] = ["x"], ["Content-Type"] = ["text/plain"] };

        (await _comparer.CompareAsync(saved, received)).Headers.Kind.ShouldBe(ComparedTextKind.Identical);
    }

    [Fact(DisplayName = "The same status and headers say so, whatever order they came in")]
    public async Task Headers_Same()
    {
        var comparison = await _comparer.CompareAsync(
            Response("", HttpStatusCode.OK, ("A", "1"), ("B", "2")), Response("", HttpStatusCode.OK, ("B", "2"), ("A", "1")));

        comparison.Headers.Kind.ShouldBe(ComparedTextKind.Identical);
    }

    [Fact(DisplayName = "A cancelled comparison stops")]
    public async Task Cancelled_Stops() => await Should.ThrowAsync<OperationCanceledException>(
        () => _comparer.CompareAsync(Response("a"), Response("b"), new CancellationToken(canceled: true)));
}
