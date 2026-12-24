using Shouldly;
using Siren.Components.Variables;

namespace Siren.Test.Services;

public class VariableReferencesTests
{
    [Fact(DisplayName = "Each reference is found with its braces and name")]
    public void Find_ReturnsEachReference()
    {
        var found = VariableReferences.Find("""{"id": {{userId}}, "at": "{{$isoDate}}"}""").ToList();

        found.Select(r => r.Name).ShouldBe(["userId", "$isoDate"]);
        found[0].ShouldBe(new VariableReference(7, 10, "userId"));
    }

    [Theory(DisplayName = "Text that sending would leave alone is not a reference")]
    [InlineData("{{api-key}}")]
    [InlineData("{{ spaced }}")]
    [InlineData("{{}}")]
    [InlineData("{single}")]
    [InlineData(null)]
    public void Find_IgnoresOtherText(string? text) => VariableReferences.Find(text).ShouldBeEmpty();

    [Fact(DisplayName = "A secret reference ends at its own braces in JSON without spaces")]
    public void Find_StopsAtTheFirstClosingBraces()
    {
        var found = VariableReferences.Find("""{"a":"{{$secret:key}}","b":"{{name}}"}""");

        found.Select(r => r.Name).ShouldBe(["$secret:key", "name"]);
    }

    [Theory(DisplayName = "A name is usable only when a reference to it would be found")]
    [InlineData("userId", true)]
    [InlineData("$uuid", true)]
    [InlineData("api-key", false)]
    [InlineData("two words", false)]
    [InlineData("a}}b", false)]
    [InlineData("", false)]
    public void IsUsable_MatchesTheReferencePattern(string name, bool usable)
        => VariableReferences.IsUsable(name).ShouldBe(usable);
}
