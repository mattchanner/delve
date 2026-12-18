using System.Text.Json;
using Delve.Engine.Mods;
using Delve.Web;

namespace Delve.Tests;

public class HelpServiceTests
{
    private static HelpService Service()
    {
        HelpService help = new();
        help.SetFiles(JsonSerializer.Serialize(BuiltInMods.Load()));
        return help;
    }

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    [Fact]
    public void Help_completes_world_members()
    {
        string source =
            "monster(\"x\", { glyph: \"x\", hp: 1, act: (me: Monster, world: World) => world.";
        JsonElement result = Parse(
            Service().Complete("monsters/x.smolt", source, 1, source.Length + 1)
        );

        string[] labels =
        [
            .. result
                .GetProperty("items")
                .EnumerateArray()
                .Select(i => i.GetProperty("label").GetString()!),
        ];
        Assert.Contains("spawnAt", labels);
        Assert.Contains("moveTowards", labels);
    }

    [Fact]
    public void Help_reports_unknown_import()
    {
        JsonElement result = Parse(
            Service().Check("monsters/x.smolt", "import \"lib/nope\" as nope\n")
        );

        Assert.Contains(result.GetProperty("problems").EnumerateArray(), p =>
            p.GetProperty("message").GetString()!.Contains("lib/nope")
        );
    }

    [Fact]
    public void Help_finds_no_problems_in_built_in_mods()
    {
        HelpService help = Service();

        foreach ((string path, string source) in BuiltInMods.Load())
        {
            JsonElement problems = Parse(help.Check(path, source)).GetProperty("problems");
            Assert.True(problems.GetArrayLength() == 0, $"{path}: {problems}");
        }
    }

    [Fact]
    public void Help_completes_an_imported_library()
    {
        string source = "import \"lib/ai\" as ai\nai.";
        JsonElement result = Parse(Service().Complete("monsters/x.smolt", source, 2, 4));

        Assert.Contains(result.GetProperty("items").EnumerateArray(), i =>
            i.GetProperty("label").GetString() == "chase"
        );
    }

    [Fact]
    public void Help_hovers_with_documentation()
    {
        string source = "let w = testWorld()\nw.moveTowards";
        JsonElement result = Parse(Service().Hover("monsters/x.smolt", source, 2, 5));

        Assert.Contains("towards", result.GetProperty("documentation").GetString());
    }

    [Fact]
    public void Help_reports_undeclared_names()
    {
        JsonElement result = Parse(Service().Check("monsters/x.smolt", "monstr(\"a\", {})\n"));

        Assert.Contains(result.GetProperty("problems").EnumerateArray(), p =>
            p.GetProperty("message").GetString()!.Contains("monstr")
        );
    }
}
