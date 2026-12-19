using Delve.Engine;
using Delve.Engine.Mods;

namespace Delve.Tests;

public class ModRuntimeTests
{
    private const string GoblinPath = "monsters/goblin.smolt";

    private static string Goblin(string act, int hp = 7) =>
        $$"""monster("goblin", { glyph: "g", hp: {{hp}}, attack: 2, act: {{act}} })""";

    private const string Chase = "(me, world) => world.moveTowards(me, world.player.pos)";
    private const string Flee = "(me, world) => world.moveAway(me, world.player.pos)";

    private static ModRuntime Start(params (string Path, string Source)[] files)
    {
        ModRuntime runtime = new(files.ToDictionary(f => f.Path, f => f.Source));
        runtime.NewGame(1);
        // An empty open room, so tests place what they need.
        (GameMap map, Position player) = FallbackLevel.OpenRoom();
        runtime.World.BeginLevel(map, player);
        return runtime;
    }

    private static Monster GoblinNearPlayer(ModRuntime runtime)
    {
        World world = runtime.World;
        Position at = new(world.Player.Pos.X + 3, world.Player.Pos.Y);
        return world.SpawnAt("goblin", at)
            ?? throw new InvalidOperationException("No room for the goblin.");
    }

    [Fact]
    public void Built_in_files_load_and_the_game_starts()
    {
        ModRuntime runtime = Start((GoblinPath, Goblin(Chase)));

        Assert.Empty(runtime.Problems);
        Assert.Equal(1, runtime.World.Level);
        Assert.NotNull(runtime.World.Content.Monster("goblin"));
    }

    [Fact]
    public void Clean_edit_replaces_behaviour_next_turn()
    {
        ModRuntime runtime = Start((GoblinPath, Goblin(Chase)));
        Monster goblin = GoblinNearPlayer(runtime);
        runtime.World.PlayerTurn(new WaitCommand());
        Assert.Equal(2, goblin.Pos.DistanceTo(runtime.World.Player.Pos));

        Assert.Empty(runtime.Update(GoblinPath, Goblin(Flee)));
        runtime.World.PlayerTurn(new WaitCommand());

        Assert.Equal(3, goblin.Pos.DistanceTo(runtime.World.Player.Pos));
    }

    [Fact]
    public void Edit_with_syntax_error_keeps_old_version_and_reports()
    {
        ModRuntime runtime = Start((GoblinPath, Goblin(Chase)));
        Monster goblin = GoblinNearPlayer(runtime);

        IReadOnlyList<ModProblem> problems = runtime.Update(GoblinPath, Goblin(Flee) + "\nlet = ");
        runtime.World.PlayerTurn(new WaitCommand());

        ModProblem problem = Assert.Single(problems);
        Assert.Equal((GoblinPath, 2, false), (problem.File, problem.Line, problem.IsRuntime));
        Assert.Equal(2, goblin.Pos.DistanceTo(runtime.World.Player.Pos));
        Assert.Equal(problems, runtime.Problems);
        Assert.Equal(Goblin(Flee) + "\nlet = ", runtime.Source(GoblinPath));
    }

    [Fact]
    public void Typo_in_a_key_keeps_previous_definitions()
    {
        ModRuntime runtime = Start((GoblinPath, Goblin(Chase)));

        IReadOnlyList<ModProblem> problems = runtime.Update(
            GoblinPath,
            """monster("goblin", { glyph: "G", hp: 9, atack: 2 })"""
        );

        Assert.Contains("MonsterDefinition has no 'atack'", Assert.Single(problems).Message);
        Assert.True(Assert.Single(problems).IsRuntime);
        Assert.Equal("g", runtime.World.Content.Monster("goblin")!.Glyph);
    }

    [Fact]
    public void Runtime_error_in_act_skips_monster_and_reports()
    {
        ModRuntime runtime = Start((GoblinPath, "\n" + Goblin("(me, world) => me.fly()")));
        Monster goblin = GoblinNearPlayer(runtime);
        Position before = goblin.Pos;

        runtime.World.PlayerTurn(new WaitCommand());

        Assert.Equal(before, goblin.Pos);
        ModProblem problem = Assert.Single(runtime.Problems);
        Assert.Equal((GoblinPath, 2, true), (problem.File, problem.Line, problem.IsRuntime));
        Assert.Contains(runtime.World.Log, line =>
            line.StartsWith("monsters/goblin.smolt line 2: ")
        );
    }

    [Fact]
    public void Same_error_is_logged_once_a_turn()
    {
        ModRuntime runtime = Start((GoblinPath, Goblin("(me, world) => me.fly()")));
        GoblinNearPlayer(runtime);
        runtime.World.SpawnNear("goblin", runtime.World.Player);

        runtime.World.PlayerTurn(new WaitCommand());

        Assert.Single(runtime.World.Log, line => line.StartsWith("monsters/goblin.smolt"));
    }

    [Fact]
    public void Infinite_loop_in_act_hits_step_limit_and_game_goes_on()
    {
        ModRuntime runtime = Start((GoblinPath, Goblin("(me, world) => { while (true) {} }")));
        GoblinNearPlayer(runtime);

        Assert.True(runtime.World.PlayerTurn(new WaitCommand()));

        Assert.Equal(1, runtime.World.Turn);
        Assert.False(runtime.World.IsOver);
        Assert.True(Assert.Single(runtime.Problems).IsRuntime);
    }

    [Fact]
    public void File_failing_on_first_load_leaves_others_loaded()
    {
        ModRuntime runtime = Start(
            ("hooks/broken.smolt", "while (true) {}"),
            (GoblinPath, Goblin(Chase))
        );

        Assert.NotNull(runtime.World.Content.Monster("goblin"));
        Assert.Equal("hooks/broken.smolt", Assert.Single(runtime.Problems).File);
    }

    [Fact]
    public void Removing_a_kind_leaves_its_monsters_idle()
    {
        ModRuntime runtime = Start((GoblinPath, Goblin(Chase)));
        Monster goblin = GoblinNearPlayer(runtime);
        Position before = goblin.Pos;

        Assert.Empty(runtime.Update(GoblinPath, ""));
        runtime.World.PlayerTurn(new WaitCommand());

        Assert.Equal(before, goblin.Pos);
        Assert.Contains(goblin, runtime.World.Monsters);
    }

    [Fact]
    public void Editing_lib_reruns_importers()
    {
        ModRuntime runtime = Start(
            ("lib/ai.smolt", "fun step(me, world) { world.moveTowards(me, world.player.pos) }"),
            (GoblinPath, "import \"lib/ai\" as ai\n" + Goblin("ai.step"))
        );
        Monster goblin = GoblinNearPlayer(runtime);

        Assert.Empty(
            runtime.Update(
                "lib/ai.smolt",
                "fun step(me, world) { world.moveAway(me, world.player.pos) }"
            )
        );
        runtime.World.PlayerTurn(new WaitCommand());

        Assert.Equal(4, goblin.Pos.DistanceTo(runtime.World.Player.Pos));
    }

    [Fact]
    public void Lib_files_load_before_the_files_importing_them()
    {
        ModRuntime runtime = Start(
            ("a.smolt", "import \"lib/ai\" as ai\n" + Goblin("ai.step")),
            ("lib/ai.smolt", "fun step(me, world) { }")
        );

        Assert.Empty(runtime.Problems);
        Assert.Equal(["lib/ai.smolt", "a.smolt"], runtime.Files);
    }

    [Fact]
    public void Print_in_a_mod_goes_to_the_log()
    {
        ModRuntime runtime = Start((GoblinPath, Goblin("(me, world) => print(\"grr\")")));
        GoblinNearPlayer(runtime);

        runtime.World.PlayerTurn(new WaitCommand());

        Assert.Contains("grr", runtime.World.Log);
    }

    [Fact]
    public void Console_sees_world_and_player()
    {
        ModRuntime runtime = Start((GoblinPath, Goblin(Chase)));

        Assert.Equal("20", runtime.Evaluate("player.hp").Trim());
        Assert.Equal("1", runtime.Evaluate("world.level").Trim());
    }

    [Fact]
    public void Console_reports_errors()
    {
        ModRuntime runtime = Start((GoblinPath, Goblin(Chase)));

        Assert.Contains("Undefined variable 'nope'", runtime.Evaluate("nope"));
    }

    [Fact]
    public void Console_reassigning_player_does_not_affect_game()
    {
        ModRuntime runtime = Start((GoblinPath, Goblin(Chase)));
        Monster goblin = GoblinNearPlayer(runtime);

        runtime.Evaluate("player = nil");
        runtime.World.PlayerTurn(new WaitCommand());

        Assert.Equal(2, goblin.Pos.DistanceTo(runtime.World.Player.Pos));
        Assert.Equal("20", runtime.Evaluate("player.hp").Trim());
    }

    [Fact]
    public void Console_can_spawn()
    {
        ModRuntime runtime = Start((GoblinPath, Goblin(Chase)));

        runtime.Evaluate("world.spawnNear(\"goblin\", player)");

        Assert.Single(runtime.World.Monsters);
    }

    [Fact]
    public void Random_builtin_is_withheld()
    {
        ModRuntime runtime = Start((GoblinPath, Goblin(Chase)));

        IReadOnlyList<ModProblem> problems = runtime.Update(
            "hooks/r.smolt",
            "let r = Random.int(1, 2)"
        );

        Assert.Contains("'Random' isn't available", Assert.Single(problems).Message);
    }

    [Fact]
    public void New_file_is_added()
    {
        ModRuntime runtime = Start((GoblinPath, Goblin(Chase)));

        runtime.Update("monsters/rat.smolt", """monster("rat", { glyph: "r", hp: 3 })""");

        Assert.Contains("monsters/rat.smolt", runtime.Files);
        Assert.NotNull(runtime.World.Content.Monster("rat"));
    }
}
