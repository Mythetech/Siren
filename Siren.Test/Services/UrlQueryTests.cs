using Shouldly;
using Siren.Components.Http.Models;
using Siren.Components.Http.QueryParams;

namespace Siren.Test.Services;

public class UrlQueryTests
{
    private static string Edit(string url, int row, Action<QueryParameterModel> change)
    {
        var rows = UrlQuery.Parse(url);
        change(rows[row]);
        return UrlQuery.Write(url, rows);
    }

    [Theory(DisplayName = "Writing back rows that nobody changed gives the same URL")]
    [InlineData("https://api.example/items?key={{apiKey}}&page=1")]
    [InlineData("https://api.example/items?q=a+b&tag=c%2Bd&path=a/b:c,d")]
    [InlineData("https://api.example/items?flag&empty=&x=1=2")]
    [InlineData("https://api.example/items?=nameless&a=1")]
    [InlineData("https://api.example/items?name=%c3%a9&literal=%7B%7Bx%7D%7D#part?a=1")]
    [InlineData("https://{{host}}/items?{{name}}={{value}}&{{$uuid}}#{{part}}")]
    [InlineData("https://{{op:vault?a=1#b}}/items?key={{op:item?a=1&b=2}}&page=1")]
    [InlineData("?page=1")]
    public void UnchangedRows_KeepTheUrl(string url)
        => UrlQuery.Write(url, UrlQuery.Parse(url)).ShouldBe(url);

    [Fact(DisplayName = "Changing one row leaves the text of the others alone")]
    public void ChangedRow_LeavesTheOthers()
        => Edit("https://api.example/items?key={{apiKey}}&q=a+b&flag&page=1#top", 3, row => row.Value = "2")
            .ShouldBe("https://api.example/items?key={{apiKey}}&q=a+b&flag&page=2#top");

    [Fact(DisplayName = "Changing a name leaves its value alone")]
    public void ChangedName_LeavesItsValue()
        => Edit("https://api.example/items?q=a+b", 0, row => row.Key = "search")
            .ShouldBe("https://api.example/items?search=a+b");

    [Theory(DisplayName = "Typed text is escaped, and the variables in it are not")]
    [InlineData("a b&c", "a%20b%26c")]
    [InlineData("+1555", "%2B1555")]
    [InlineData("{{token}}", "{{token}}")]
    [InlineData("a b {{$uuid}} é", "a%20b%20{{$uuid}}%20%C3%A9")]
    [InlineData("{{not a variable}}", "%7B%7Bnot%20a%20variable%7D%7D")]
    [InlineData(null, "")]
    public void TypedText_IsEscaped(string? typed, string written)
        => Edit("https://api.example/items?q=old", 0, row => row.Value = typed)
            .ShouldBe($"https://api.example/items?q={written}");

    [Fact(DisplayName = "Rows show decoded text")]
    public void Rows_AreDecoded()
    {
        var rows = UrlQuery.Parse("https://api.example/items?first%20name=J%C3%BCrgen&key={{op:item?a=1&b=2}}");

        rows.Select(row => (row.Key, row.Value)).ShouldBe([("first name", "Jürgen"), ("key", "{{op:item?a=1&b=2}}")]);
    }

    [Fact(DisplayName = "An escaped variable is shown as it is written, and typing it again makes it a variable")]
    public void EscapedVariable_CanBeTypedAgain()
    {
        const string url = "https://api.example/items?key=%7B%7BapiKey%7D%7D";

        UrlQuery.Parse(url).ShouldHaveSingleItem().Value.ShouldBe("%7B%7BapiKey%7D%7D");
        Edit(url, 0, row => row.Value = "{{apiKey}}").ShouldBe("https://api.example/items?key={{apiKey}}");
    }

    [Fact(DisplayName = "A row that is switched off leaves the URL, and comes back as it was written")]
    public void DisabledRow_ComesBackAsWritten()
    {
        const string url = "https://api.example/items?q=a+b&page=1";
        var rows = UrlQuery.Parse(url);

        rows[0].Enabled = false;
        var without = UrlQuery.Write(url, rows);
        rows[0].Enabled = true;

        without.ShouldBe("https://api.example/items?page=1");
        UrlQuery.Write(without, rows).ShouldBe(url);
    }

    [Fact(DisplayName = "A row without a name is not written")]
    public void NamelessRow_IsNotWritten()
    {
        var rows = UrlQuery.Parse("https://api.example/items?a=1");
        rows[0].Key = "";
        rows.Add(new QueryParameterModel { Key = "", Value = "" });

        UrlQuery.Write("https://api.example/items?a=1#top", rows).ShouldBe("https://api.example/items#top");
    }

    [Fact(DisplayName = "Rows can be added before there is a URL")]
    public void NoUrl_StartsWithTheQuery()
        => UrlQuery.Write(null, [new QueryParameterModel { Key = "key", Value = "{{apiKey}}" }]).ShouldBe("?key={{apiKey}}");
}
