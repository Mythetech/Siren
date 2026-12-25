using System.Text.Json;
using Shouldly;
using Siren.Components.Editing;

namespace Siren.Test.Editing;

public class TemplatedJsonTests
{
    [Theory(DisplayName = "Variables outside strings are covered by strings of the same length")]
    [InlineData("""{"id": {{userId}}, "name": "{{name}}"}""")]
    [InlineData("""{ {{key}}: 1 }""")]
    [InlineData("""[{{a}}{{b}}, 1{{c}}, {{major}}.{{minor}}, -{{n}}]""")]
    [InlineData("{{body}}")]
    [InlineData("""{"quote": "a \" {{x}}", "id": {{y}}}""")]
    public void Covered_IsJson(string text)
    {
        var json = new TemplatedJson(text);

        Should.NotThrow(() => JsonDocument.Parse(json.Covered));
        json.Covered.Length.ShouldBe(text.Length);
        json.Uncover(json.Covered).ShouldBe(text);
    }

    [Fact(DisplayName = "Variables inside strings stay as they are")]
    public void Covered_KeepsStrings()
        => new TemplatedJson("""{"name": "{{name}}"}""").Covered.ShouldBe("""{"name": "{{name}}"}""");

    [Fact(DisplayName = "The variables go back in the order they came, whatever the spacing")]
    public void Uncover_KeepsTheOrder()
    {
        var json = new TemplatedJson("""{"a":{{x}},"b":[{{y}},"{{z}}"]}""");

        var spaced = json.Covered.Replace(":", ": ").Replace(",", ", ");

        json.Uncover(spaced).ShouldBe("""{"a": {{x}}, "b": [{{y}}, "{{z}}"]}""");
    }

    [Fact(DisplayName = "Text that already holds the filler is left alone")]
    public void Filler_InTheText()
    {
        var text = "{\"a\": \"" + TemplatedJson.Filler + "\", \"b\": {{x}}}";

        new TemplatedJson(text).Covered.ShouldBe(text);
    }
}
