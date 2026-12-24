using Shouldly;
using Siren.Components.Http.Comparison;

namespace Siren.Test.Services;

public class JsonLayoutTests
{
    private static string Indent(string json, string? keyOrder = null)
    {
        using var value = JsonLayout.TryParse(json).ShouldNotBeNull();
        using var order = keyOrder is null ? null : JsonLayout.TryParse(keyOrder).ShouldNotBeNull();
        return JsonLayout.Indent(value.RootElement, order?.RootElement);
    }

    private static string Keys(string indented) =>
        string.Concat(indented.Split('\n').Where(line => line.Contains("\":")).Select(line => line.Trim()[1]));

    [Fact(DisplayName = "JSON is indented with line feeds and keeps its characters and numbers as written")]
    public void Indents()
    {
        Indent("""{"name":"Zoë <b>","n":1.00,"list":[1,{}]}""").ShouldBe(
            """
            {
              "name": "Zoë <b>",
              "n": 1.00,
              "list": [
                1,
                {}
              ]
            }
            """.ReplaceLineEndings("\n"));
    }

    [Theory(DisplayName = "Text that is not JSON does not parse")]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("<html></html>")]
    [InlineData("{\"a\":1} trailing")]
    [InlineData("{\"a\":1}\n{\"a\":2}")]
    public void NotJson_DoesNotParse(string text) => JsonLayout.TryParse(text).ShouldBeNull();

    [Theory(DisplayName = "Keys follow the other object's order, and a key only this side has stays after its neighbor")]
    [InlineData("""{"a":1,"b":2,"c":3}""", """{"c":0,"a":0,"b":0}""", "cab")]
    [InlineData("""{"a":1,"x":2,"b":3}""", """{"b":0,"a":0}""", "bax")]
    [InlineData("""{"x":1,"a":2,"b":3}""", """{"b":0,"a":0}""", "xba")]
    [InlineData("""{"a":1,"x":2,"b":3}""", """{"a":0,"y":0,"b":0}""", "axb")]
    [InlineData("""{"a":1,"b":2}""", """{"c":0}""", "ab")]
    [InlineData("""{"a":1,"b":2}""", """[1]""", "ab")]
    public void Keys_FollowTheOtherOrder(string json, string order, string expected) =>
        Keys(Indent(json, order)).ShouldBe(expected);

    [Fact(DisplayName = "Keys are put in order inside nested objects and the items of lists")]
    public void NestedKeys_FollowTheOtherOrder()
    {
        var json = """{"o":{"a":1,"b":2},"l":[{"c":1,"d":2},{"c":3,"d":4},{"c":5,"d":6}]}""";
        var order = """{"l":[{"d":0,"c":0}],"o":{"b":0,"a":0}}""";

        Keys(Indent(json, order)).ShouldBe("ldcdcdcoba");
    }

    [Fact(DisplayName = "The items of a list keep their order")]
    public void ListOrder_IsKept() => Indent("[2,1]", "[1,2]").ShouldBe("[\n  2,\n  1\n]");

    [Fact(DisplayName = "An object that repeats a key keeps every value in the order it came")]
    public void RepeatedKeys_KeepTheirOrder() =>
        Indent("""{"b":1,"a":2,"b":3}""", """{"a":0,"b":0}""").ShouldBe("{\n  \"b\": 1,\n  \"a\": 2,\n  \"b\": 3\n}");
}
