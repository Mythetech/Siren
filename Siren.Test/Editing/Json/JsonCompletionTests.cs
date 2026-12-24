using System.Text.RegularExpressions;
using Mythetech.Editor.Core;
using Shouldly;
using Siren.Components.Editing;
using Siren.Components.Editing.Json;

namespace Siren.Test.Editing.Json;

public class JsonCompletionTests
{
    private static readonly JsonSchema Pet = JsonSchema.TryParse("""
        {
          "$ref": "#/components/schemas/Pet",
          "components": { "schemas": {
            "Pet": {
              "type": "object",
              "required": ["name"],
              "properties": {
                "id": { "type": "integer", "format": "int64" },
                "name": { "type": "string", "description": "What it answers to" },
                "status": { "type": "string", "enum": ["available", "pending", "sold"] },
                "vaccinated": { "type": "boolean" },
                "category": { "$ref": "#/components/schemas/Category" },
                "tags": { "type": "array", "items": { "$ref": "#/components/schemas/Tag" } },
                "parent": { "$ref": "#/components/schemas/Pet" },
                "size": { "type": "string", "default": "small", "enum": ["small", "large"] },
                "note": { "type": "string", "nullable": true }
              }
            },
            "Category": { "allOf": [ { "$ref": "#/components/schemas/Tag" }, { "properties": { "rank": { "type": "number" } } } ] },
            "Tag": { "type": "object", "properties": { "label": { "type": "string" } } }
          } }
        }
        """)!;

    private static IReadOnlyList<CompletionItem> Complete(string marked, JsonSchema? schema = null)
    {
        var (text, position) = Caret.Parse(marked);
        return JsonCompletion.Complete(new TemplatedJson(text), position, schema);
    }

    private static string[] Labels(string marked, JsonSchema? schema = null) => [.. Complete(marked, schema).Select(item => item.Label)];

    // The text after accepting the item, with a | where the cursor or the selection starts
    private static string Accept(string marked, string label, JsonSchema? schema = null)
    {
        var (text, _) = Caret.Parse(marked);
        var item = Complete(marked, schema).Single(item => item.Label == label);
        var insert = item.InsertText ?? item.Label;
        if (item.IsSnippet)
            insert = Regex.Replace(insert, @"\$\{1:([^}]*)\}|\$1", match => "|" + match.Groups[1].Value);

        return text[..item.Range!.Value.From] + insert + text[item.Range.Value.To..];
    }

    [Theory(DisplayName = "An object's schema names what can go in it")]
    [InlineData("""{ "|" }""")]
    [InlineData("""{ | }""")]
    [InlineData("""{"|""")]
    [InlineData("""{ "other": 1, "|" }""")]
    [InlineData("{\n  \"other\": 1\n  \"|\"\n}")]
    [InlineData("""{ "parent": { "parent": { "|" } } }""")]
    public void Names_ComeFromTheSchema(string marked)
        => Labels(marked, Pet).ShouldBe(["id", "name", "status", "vaccinated", "category", "tags", "parent", "size", "note"]);

    [Fact(DisplayName = "Names the object already has are left out, apart from the one being typed")]
    public void Names_LeaveOutTheOnesThere()
    {
        var labels = Labels("""{ "id": 1, "na|me": "Rex", "tags": [] }""", Pet);

        labels.ShouldContain("name");
        labels.ShouldNotContain("id");
        labels.ShouldNotContain("tags");
    }

    [Fact(DisplayName = "References and combined schemas are followed")]
    public void Names_FollowReferences()
    {
        Labels("""{ "category": { "|" } }""", Pet).ShouldBe(["label", "rank"]);
        Labels("""{ "tags": [ {}, { "|" } ] }""", Pet).ShouldBe(["label"]);
    }

    [Theory(DisplayName = "A name brings its colon and a value of its type")]
    [InlineData("name", """{ "name": "|" }""")]
    [InlineData("id", """{ "id": |0 }""")]
    [InlineData("status", """{ "status": "|" }""")]
    [InlineData("category", """{ "category": {|} }""")]
    [InlineData("tags", """{ "tags": [|] }""")]
    [InlineData("size", """{ "size": |"small" }""")]
    [InlineData("note", """{ "note": "|" }""")]
    public void Name_BringsAValue(string name, string expected)
    {
        Accept("""{ "|" }""", name, Pet).ShouldBe(expected);
        Accept("""{ | }""", name, Pet).ShouldBe(expected);
    }

    [Fact(DisplayName = "A name typed before another property brings the comma between them")]
    public void Name_BringsAComma()
        => Accept("{\n  \"|\"\n  \"id\": 1\n}", "name", Pet).ShouldBe("{\n  \"name\": \"|\",\n  \"id\": 1\n}");

    [Fact(DisplayName = "Changing a name leaves its value alone")]
    public void Name_KeepsTheValue()
        => Accept("""{ "st|x": "sold" }""", "status", Pet).ShouldBe("""{ "status": "sold" }""");

    [Fact(DisplayName = "A name says its type and whether it is required")]
    public void Name_SaysItsType()
    {
        var items = Complete("""{ "|" }""", Pet).ToDictionary(item => item.Label, item => item.Detail);

        items["name"].ShouldBe("string, required");
        items["id"].ShouldBe("integer (int64)");
        items["tags"].ShouldBe("array of object");
        items["note"].ShouldBe("string or null");
    }

    [Fact(DisplayName = "A value that may be null, of a type that isn't known, is left to fill in")]
    public void Name_OfNullableUnknown()
    {
        var schema = JsonSchema.TryParse("""{ "properties": { "owner": { "nullable": true, "allOf": [ { "$ref": "#/$defs/Gone" } ] } } }""");

        Accept("""{ "|" }""", "owner", schema).ShouldBe("""{ "owner": | }""");
        Labels("""{ "owner": | }""", schema).ShouldBe(["null"]);
    }

    [Theory(DisplayName = "Choices open the list again once their name is in")]
    [InlineData("status", true)]
    [InlineData("vaccinated", true)]
    [InlineData("name", false)]
    public void Name_WithChoices_ReopensTheList(string name, bool reopens)
        => Complete("""{ "|" }""", Pet).Single(item => item.Label == name).ReopensCompletion.ShouldBe(reopens);

    [Fact(DisplayName = "An enum's values are offered, with quotes unless they are there")]
    public void Values_ComeFromTheSchema()
    {
        Labels("""{ "status": "|" }""", Pet).ShouldBe(["available", "pending", "sold"]);
        Labels("""{ "status": | }""", Pet).ShouldBe(["\"available\"", "\"pending\"", "\"sold\""]);
        Accept("""{ "status": "av|" }""", "available", Pet).ShouldBe("""{ "status": "available" }""");
        Accept("""{ "status": | }""", "\"sold\"", Pet).ShouldBe("""{ "status": "sold" }""");
        Accept("""{ "status": "|" "id": 1 }""", "sold", Pet).ShouldBe("""{ "status": "sold", "id": 1 }""");
    }

    [Fact(DisplayName = "True, false and null are offered where the schema allows them, and not inside quotes")]
    public void Values_OfOtherTypes()
    {
        Labels("""{ "vaccinated": | }""", Pet).ShouldBe(["true", "false"]);
        Labels("""{ "vaccinated": t| }""", Pet).ShouldBe(["true", "false"]);
        Labels("""{ "vaccinated": "|" }""", Pet).ShouldBeEmpty();
        Labels("""{ "note": | }""", Pet).ShouldBe(["null"]);
    }

    [Fact(DisplayName = "Text after a string that isn't closed yet is kept")]
    public void Unclosed_KeepsWhatFollows()
    {
        Accept("""{"status":"so|}""", "sold", Pet).ShouldBe("""{"status":"sold"}""");
        Accept("""{"na|: 1}""", "name", Pet).ShouldContain(": 1}");
    }

    [Theory(DisplayName = "Nothing is offered where neither a name nor a value goes")]
    [InlineData("""{ "name"| }""")]
    [InlineData("""{ "name": "Rex"| }""")]
    [InlineData("""{ "name": "Rex" | }""")]
    [InlineData("""{ "category": {}| }""")]
    [InlineData("""{ "name": {{host}}| }""")]
    [InlineData("""{ "name": "|" }""")]
    public void Nothing_ElsewhereInAnObject(string marked) => Labels(marked, Pet).ShouldBeEmpty();

    [Fact(DisplayName = "Without a schema, names come from the other items of the array")]
    public void WithoutSchema_NamesOfOtherItems()
    {
        const string text = """[ { "id": 1, "name": "Rex" }, { "id": 2, "|" } ]""";

        Labels(text).ShouldBe(["name"]);
        Accept(text, "name").ShouldBe("""[ { "id": 1, "name": "Rex" }, { "id": 2, "name": "|" } ]""");
    }

    [Fact(DisplayName = "Without a schema, names and values come from the same property elsewhere")]
    public void WithoutSchema_SamePropertyElsewhere()
    {
        Labels("""{ "from": { "address": { "city": "Oslo" } }, "to": { "address": { "|" } } }""").ShouldBe(["city"]);
        Labels("""[ { "role": "admin" }, { "role": "user" }, { "role": "|" } ]""").ShouldBe(["admin", "user"]);
    }

    [Fact(DisplayName = "Names with characters JSON or a snippet gives a meaning to are inserted as they are")]
    public void Name_WithSpecialCharacters()
    {
        var schema = JsonSchema.TryParse("""{ "properties": { "a\"$b}": { "type": "string" } } }""");

        Complete("""{ "|" }""", schema).ShouldHaveSingleItem().InsertText.ShouldBe("a\\\\\"\\$b\\}\": \"$1\"");
    }

    [Fact(DisplayName = "A schema that combines very many others is read in part")]
    public void HugeSchema_IsReadInPart()
    {
        var parts = string.Join(",", Enumerable.Range(0, 1000).Select(i => $$"""{ "$ref": "#/$defs/d{{i}}" }"""));
        var definitions = string.Join(",", Enumerable.Range(0, 1000).Select(i => $$""" "d{{i}}": { "properties": { "p{{i}}": {} } }"""));

        var schema = JsonSchema.TryParse($$"""{ "anyOf": [{{parts}}], "$defs": { {{definitions}} } }""").ShouldNotBeNull();

        schema.Root.Properties.Count.ShouldBeInRange(1, 256);
    }

    [Fact(DisplayName = "A schema that is not one, or JSON that never ends, does no harm")]
    public void Odd_Input()
    {
        JsonSchema.TryParse("[1]").ShouldBeNull();
        JsonSchema.TryParse("{").ShouldBeNull();
        Labels(new string('[', 100_000) + "|").ShouldBeEmpty();
        Labels("|").ShouldBeEmpty();
        Labels("""{ "a": { "$ref": "|" } }""", JsonSchema.TryParse("""{ "$ref": "#" }""")).ShouldBeEmpty();
    }
}
