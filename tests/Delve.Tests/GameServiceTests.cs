using System.Text.Json;
using Delve.Engine.Mods;
using Delve.Web;

namespace Delve.Tests;

public class GameServiceTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    private static GameService Started(int seed = 1)
    {
        GameService game = new();
        game.Start(seed, JsonSerializer.Serialize(BuiltInMods.Load()));
        return game;
    }

    [Fact]
    public void Start_gives_a_frame()
    {
        GameService game = new();
        JsonElement frame = Parse(game.Start(4, JsonSerializer.Serialize(BuiltInMods.Load())));

        Assert.Equal(60, frame.GetProperty("width").GetInt32());
        Assert.Equal(4, frame.GetProperty("status").GetProperty("seed").GetInt32());
        Assert.Equal(0, frame.GetProperty("problems").GetArrayLength());
    }

    [Fact]
    public void Commands_take_turns()
    {
        GameService game = Started();

        JsonElement frame = Parse(game.Command("wait"));

        Assert.Equal(1, frame.GetProperty("status").GetProperty("turn").GetInt32());
    }

    [Fact]
    public void Unknown_command_changes_nothing()
    {
        GameService game = Started();

        JsonElement frame = Parse(game.Command("fly"));

        Assert.Equal(0, frame.GetProperty("status").GetProperty("turn").GetInt32());
    }

    [Fact]
    public void Update_returns_problems_and_frame()
    {
        GameService game = Started();

        JsonElement result = Parse(game.Update("monsters/goblin.smolt", "monster(\"goblin\", {"));

        Assert.True(result.GetProperty("problems").GetArrayLength() > 0);
        Assert.True(result.GetProperty("frame").GetProperty("problems").GetArrayLength() > 0);
    }

    [Fact]
    public void Console_returns_output_and_frame()
    {
        GameService game = Started();

        JsonElement result = Parse(game.Console("player.hp"));

        Assert.Equal("20", result.GetProperty("output").GetString()!.Trim());
        Assert.Equal(
            20,
            result.GetProperty("frame").GetProperty("status").GetProperty("hp").GetInt32()
        );
    }

    [Fact]
    public void Commands_before_start_say_so()
    {
        Assert.Contains("error", new GameService().Command("wait"));
    }
}
