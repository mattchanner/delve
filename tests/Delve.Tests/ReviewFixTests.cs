using Delve.Engine;
using Delve.Engine.Mods;
using Smolt;

namespace Delve.Tests;

/// <summary>What the final review of the first playable found, each pinned by a test.</summary>
public class ReviewFixTests
{
    private const string GoblinPath = "monsters/goblin.smolt";

    private static ModRuntime Start(params (string Path, string Source)[] files)
    {
        ModRuntime runtime = new(files.ToDictionary(f => f.Path, f => f.Source));
        runtime.NewGame(1);
        (GameMap map, Position player) = FallbackLevel.OpenRoom();
        runtime.World.BeginLevel(map, player);
        return runtime;
    }

    private static Position NextToPlayer(World world, int dx = 3) =>
        new(world.Player.Pos.X + dx, world.Player.Pos.Y);

    // --- Mods can't hang the game ----------------------------------------------------------------

    [Theory]
    [InlineData("sleep(1)", "sleep")]
    [InlineData("let line = input()", "input")]
    public void Builtins_that_wait_are_withheld(string source, string name)
    {
        ModRuntime runtime = Start();

        IReadOnlyList<ModProblem> problems = runtime.Update("hooks/wait.smolt", source);

        Assert.Contains($"'{name}' isn't available", Assert.Single(problems).Message);
    }

    [Fact]
    public void A_failing_act_is_not_called_again_that_turn()
    {
        ModRuntime runtime = Start(
            (
                GoblinPath,
                """
                fun act(me, world) {
                    world.message("acting")
                    while (true) {}
                }
                monster("goblin", { glyph: "g", hp: 7, act: act })
                """
            )
        );
        World world = runtime.World;
        world.SpawnAt("goblin", NextToPlayer(world, 3));
        world.SpawnAt("goblin", NextToPlayer(world, 4));
        world.SpawnAt("goblin", NextToPlayer(world, 5));

        world.PlayerTurn(new WaitCommand());

        Assert.Single(world.Log, line => line == "acting");
        Assert.Contains(runtime.Problems, p => p.File == GoblinPath && p.IsRuntime);
    }

    [Fact]
    public void A_list_that_holds_itself_doesnt_crash_the_game()
    {
        ModRuntime runtime = Start(
            (
                GoblinPath,
                """
                fun act(me, world) {
                    let a = [1]
                    a.add(a)
                    let b = [1]
                    b.add(b)
                    world.message("${a}")
                    world.message("${a == b}")
                }
                monster("goblin", { glyph: "g", hp: 7, act: act })
                """
            )
        );
        World world = runtime.World;
        world.SpawnAt("goblin", NextToPlayer(world));

        Assert.Equal("[1, [...]]", runtime.Evaluate("let a = [1]\na.add(a)\na").Trim());
        world.PlayerTurn(new WaitCommand());

        Assert.Contains("[1, [...]]", world.Log);
        Assert.Contains(
            runtime.Problems,
            p => p.File == GoblinPath && p.Message.Contains("nested too deeply to compare")
        );
        Assert.False(world.IsOver);
    }

    // --- Registering only while a file loads ---------------------------------------------------

    [Fact]
    public void Registering_during_play_is_refused()
    {
        ModRuntime runtime = Start(
            (
                "hooks/zz.smolt",
                """
                fun h(n, world) {
                    on("turn", h)
                    monster("bat", { glyph: "b", hp: 1 })
                }
                on("turn", h)
                """
            ),
            (GoblinPath, """monster("goblin", { glyph: "g", hp: 7 })""")
        );

        for (int i = 0; i < 3; i++)
            runtime.World.PlayerTurn(new WaitCommand());

        Assert.Single(runtime.Content.HooksFor("turn"));
        Assert.Null(runtime.Content.Monster("bat"));
        Assert.Contains(runtime.Problems, p =>
            p.File == "hooks/zz.smolt" && p.Message.Contains("while a mod file loads")
        );
    }

    [Fact]
    public async Task Mod_tests_can_still_register()
    {
        TestResults results = await ModTests.RunAsync(
            """
            monster("rat", { glyph: "r", hp: 3 })
            fun testRat() {
                let world = testWorld()
                assert(world.spawnAt("rat", Position(3, 3)) != nil)
            }
            """,
            new Dictionary<string, string>()
        );

        TestOutcome test = Assert.Single(results.Tests);
        Assert.True(test.Passed, $"{test.Error}");
    }

    // --- The console ---------------------------------------------------------------------------

    [Fact]
    public void A_file_edited_after_the_console_wins()
    {
        ModRuntime runtime = Start((GoblinPath, """monster("goblin", { glyph: "g", hp: 7 })"""));
        runtime.Evaluate("""monster("goblin", { glyph: "G", hp: 7 })""");
        Assert.Equal("G", runtime.Content.Monster("goblin")!.Glyph);

        runtime.Update(GoblinPath, """monster("goblin", { glyph: "q", hp: 7 })""");

        Assert.Equal("q", runtime.Content.Monster("goblin")!.Glyph);
    }

    [Fact]
    public void A_new_run_drops_what_the_console_registered()
    {
        ModRuntime runtime = Start();
        runtime.Evaluate("""on("turn", (n, world) => world.message("tick"))""");
        runtime.Evaluate("""monster("bat", { glyph: "b", hp: 1 })""");
        Assert.Single(runtime.Content.HooksFor("turn"));

        runtime.NewGame(2);

        Assert.Empty(runtime.Content.HooksFor("turn"));
        Assert.Null(runtime.Content.Monster("bat"));
    }

    [Fact]
    public void Console_registrations_add_up()
    {
        ModRuntime runtime = Start();
        runtime.Evaluate("""monster("bat", { glyph: "b", hp: 1 })""");
        runtime.Evaluate("""monster("owl", { glyph: "o", hp: 1 })""");

        Assert.NotNull(runtime.Content.Monster("bat"));
        Assert.NotNull(runtime.Content.Monster("owl"));
    }

    // --- A dead player ------------------------------------------------------------------------

    [Fact]
    public void A_dead_players_command_ends_the_game_instead()
    {
        ModRuntime runtime = Start();
        World world = runtime.World;
        world.PlaceItem("amulet", world.Player.Pos);
        world.Player.Hp = 0;

        Assert.True(world.PlayerTurn(new PickUpCommand()));

        Assert.True(world.IsOver);
        Assert.False(world.Won);
    }

    [Fact]
    public void Dying_in_a_turn_hook_ends_the_game_that_turn()
    {
        ModRuntime runtime = Start(
            ("hooks/doom.smolt", """on("turn", (n, world) => { world.player.hp = 0 })""")
        );

        runtime.World.PlayerTurn(new WaitCommand());

        Assert.True(runtime.World.IsOver);
    }

    [Fact]
    public void Dying_from_the_console_ends_the_game()
    {
        ModRuntime runtime = Start();

        runtime.Evaluate("player.hp = 0");

        Assert.True(runtime.World.IsOver);
    }

    // --- The map is read-only to scripts --------------------------------------------------------

    [Theory]
    [InlineData("world.map.setTile(player.pos, Tile.Wall)")]
    [InlineData("world.map.markVisible(Position(1, 1))")]
    [InlineData("world.map.clearVisible()")]
    [InlineData("GameMap(20000, 20000)")]
    [InlineData("Player()")]
    public void Scripts_cant_change_the_map_or_make_engine_objects(string entry)
    {
        ModRuntime runtime = Start();
        Tile before = runtime.World.Map.TileAt(runtime.World.Player.Pos);

        string output = runtime.Evaluate(entry);

        Assert.Contains("[line 1]", output);
        Assert.Equal(before, runtime.World.Map.TileAt(runtime.World.Player.Pos));
    }

    [Fact]
    public void A_kept_level_builder_cant_change_the_live_map()
    {
        ModRuntime runtime = new(
            new Dictionary<string, string>
            {
                ["levels/keep.smolt"] = """
                let kept = nil
                generator({
                    generate: (level) => {
                        kept = level
                        level.room(2, 2, 10, 6)
                        level.placePlayer(Position(3, 3))
                        level.placeStairs(Position(10, 6))
                    }
                })
                on("turn", (n, world) => kept.setTile(4, 4, Tile.Wall))
                """,
            }
        );
        runtime.NewGame(1);

        runtime.World.PlayerTurn(new WaitCommand());

        Assert.Equal(Tile.Floor, runtime.World.Map.TileAt(new Position(4, 4)));
        Assert.Contains(runtime.Problems, p => p.Message.Contains("already built"));
    }
}
