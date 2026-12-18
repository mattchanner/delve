using Delve.Engine;
using Delve.Engine.Mods;
using Smolt;

namespace Delve.Tests;

public class BuiltInModTests
{
    private static readonly IReadOnlyDictionary<string, string> Files = BuiltInMods.Load();

    public static TheoryData<string> ContentFiles() =>
        [.. Files.Keys.Where(p => !p.StartsWith("lib/"))];

    [Fact]
    public void Every_planned_file_is_there()
    {
        string[] expected =
        [
            "lib/ai.smolt",
            "monsters/rat.smolt",
            "monsters/goblin.smolt",
            "monsters/archer.smolt",
            "monsters/slime.smolt",
            "monsters/ghost.smolt",
            "monsters/ogre.smolt",
            "items/potion.smolt",
            "items/dagger.smolt",
            "items/teleport.smolt",
            "items/bomb.smolt",
            "items/amulet.smolt",
            "levels/generate.smolt",
            "hooks/examples.smolt",
        ];

        Assert.Equal(expected.Order(), Files.Keys.Order());
    }

    [Fact]
    public void Built_in_mods_load_without_problems()
    {
        ModRuntime runtime = new(Files);
        runtime.NewGame(1);

        Assert.Empty(runtime.Problems);
        Assert.Equal(
            ["archer", "ghost", "goblin", "ogre", "rat", "slime"],
            runtime.Content.MonsterIds.Order()
        );
    }

    [Theory]
    [MemberData(nameof(ContentFiles))]
    public async Task Built_in_mod_tests_pass(string path)
    {
        TestResults results = await ModTests.RunAsync(Files[path], Files);

        Assert.DoesNotContain(results.Diagnostics, d => !d.IsWarning);
        foreach (TestOutcome test in results.Tests)
            Assert.True(test.Passed, $"{path} {test.Name}: {test.Error}\n{test.Output}");
    }

    [Fact]
    public void Every_monster_has_a_test()
    {
        foreach (string path in Files.Keys.Where(p => p.StartsWith("monsters/")))
            Assert.Contains("fun test", Files[path]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void A_seeded_game_with_built_in_mods_plays_100_turns_without_problems(int seed)
    {
        ModRuntime runtime = new(Files);
        runtime.NewGame(seed);
        World world = runtime.World;
        Direction[] ways = Enum.GetValues<Direction>();

        for (int i = 0; i < 100 && !world.IsOver; i++)
        {
            world.Player.Hp = world.Player.MaxHp;
            if (!world.PlayerTurn(new MoveCommand(ways[i % ways.Length])))
                world.PlayerTurn(new WaitCommand());
        }

        Assert.Empty(runtime.Problems);
    }

    [Fact]
    public void Every_floor_generates_and_the_last_has_the_amulet()
    {
        ModRuntime runtime = new(Files);
        runtime.NewGame(7);

        for (int i = 1; i < World.LastLevel; i++)
            GeneratorTests.GoDown(runtime.World);

        Assert.Empty(runtime.Problems);
        Assert.Contains(runtime.World.Items, item => item.Kind == "amulet");
    }

    [Fact]
    public void Goblin_hint_works()
    {
        ModRuntime runtime = new(Files);
        string goblin = runtime.Source("monsters/goblin.smolt");
        const string Hint = "if (me.hp < me.maxHp / 2) return ai.flee(me, world.player, world)";
        Assert.Contains("//     " + Hint, goblin);

        string edited = goblin.Replace(
            "fun act(me: Monster, world: World) {\n",
            "fun act(me: Monster, world: World) {\n    " + Hint + "\n"
        );

        Assert.Empty(runtime.Update("monsters/goblin.smolt", edited));
    }
}
