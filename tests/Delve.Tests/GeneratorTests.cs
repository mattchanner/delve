using Delve.Engine;
using Delve.Engine.Mods;

namespace Delve.Tests;

public class GeneratorTests
{
    private const string OneRoom = """
        generator({
            generate: (level) => {
                level.room(2, 2, 10, 6)
                level.placePlayer(Position(3, 3))
                if (level.number < 5) level.placeStairs(Position(10, 6))
                level.spawn("goblin", Position(8, 4))
                level.placeItem("potion", Position(4, 3))
            }
        })
        """;

    private const string Goblin = """monster("goblin", { glyph: "g", hp: 7 })""";

    private const string Potion = """
        item("potion", {
            name: "potion", glyph: "!",
            onUse: (item, user, world) => { user.hp += 5; return true },
            onPickUp: (item, user, world) => world.message("It glows.")
        })
        """;

    internal static ModRuntime Start(params (string Path, string Source)[] files)
    {
        ModRuntime runtime = new(files.ToDictionary(f => f.Path, f => f.Source));
        runtime.NewGame(3);
        return runtime;
    }

    internal static Position Stairs(GameMap map)
    {
        for (int y = 0; y < map.Height; y++)
        for (int x = 0; x < map.Width; x++)
            if (map.TileAt(new Position(x, y)) == Tile.StairsDown)
                return new Position(x, y);
        throw new InvalidOperationException("No stairs.");
    }

    internal static void GoDown(World world)
    {
        world.Monsters.ToList().ForEach(m => m.Hp = 0);
        Assert.True(world.Teleport(world.Player, Stairs(world.Map)));
        Assert.True(world.PlayerTurn(new DescendCommand()));
    }

    [Fact]
    public void Generator_builds_the_floor()
    {
        ModRuntime runtime = Start(
            ("levels/generate.smolt", OneRoom),
            ("monsters/goblin.smolt", Goblin),
            ("items/potion.smolt", Potion)
        );
        World world = runtime.World;

        Assert.Empty(runtime.Problems);
        Assert.Equal((60, 30), (world.Map.Width, world.Map.Height));
        Assert.Equal(new Position(3, 3), world.Player.Pos);
        Assert.Equal(Tile.StairsDown, world.Map.TileAt(new Position(10, 6)));
        Assert.Equal(new Position(8, 4), Assert.Single(world.Monsters).Pos);
        Assert.Equal("potion", Assert.Single(world.Items).Kind);
    }

    [Fact]
    public void Use_consumes_when_onUse_returns_true()
    {
        ModRuntime runtime = Start(
            ("levels/generate.smolt", OneRoom),
            ("items/potion.smolt", Potion)
        );
        World world = runtime.World;
        world.Player.Hp = 10;
        world.Teleport(world.Player, new Position(4, 3));
        world.PlayerTurn(new PickUpCommand());

        Assert.True(world.PlayerTurn(new UseCommand(1)));

        Assert.Equal(15, world.Player.Hp);
        Assert.Empty(world.Player.Inventory);
    }

    [Fact]
    public void Item_without_onUse_stays()
    {
        ModRuntime runtime = Start(
            ("levels/generate.smolt", OneRoom),
            ("items/potion.smolt", """item("potion", { name: "rock", glyph: "*" })""")
        );
        World world = runtime.World;
        world.Teleport(world.Player, new Position(4, 3));
        world.PlayerTurn(new PickUpCommand());

        world.PlayerTurn(new UseCommand(1));

        Assert.Single(world.Player.Inventory);
        Assert.Contains("You can't use the rock.", world.Log);
    }

    [Fact]
    public void PickUp_raises_hook_and_onPickUp()
    {
        ModRuntime runtime = Start(
            ("levels/generate.smolt", OneRoom),
            ("items/potion.smolt", Potion),
            ("hooks/h.smolt", """on("pickUp", (item, who, world) => print("got " + item.kind))""")
        );
        World world = runtime.World;
        world.Teleport(world.Player, new Position(4, 3));

        world.PlayerTurn(new PickUpCommand());

        Assert.Contains("It glows.", world.Log);
        Assert.Contains("got potion", world.Log);
    }

    [Fact]
    public void A_failing_onPickUp_is_reported_on_its_file()
    {
        ModRuntime runtime = Start(
            ("levels/generate.smolt", OneRoom),
            (
                "items/potion.smolt",
                """
                item("potion", {
                    name: "potion", glyph: "!",
                    onPickUp: (item, user, world) => item.nope()
                })
                """
            )
        );
        World world = runtime.World;
        world.Teleport(world.Player, new Position(4, 3));

        world.PlayerTurn(new PickUpCommand());

        ModProblem problem = Assert.Single(runtime.Problems);
        Assert.Equal(
            ("items/potion.smolt", 3, true),
            (problem.File, problem.Line, problem.IsRuntime)
        );
        Assert.Single(world.Player.Inventory);
    }

    [Fact]
    public void Generator_failure_falls_back_and_reports()
    {
        ModRuntime runtime = Start(
            ("levels/generate.smolt", "generator({ generate: (level) => level.nope() })")
        );

        Assert.Equal("levels/generate.smolt", Assert.Single(runtime.Problems).File);
        Assert.True(runtime.World.Map.IsWalkable(runtime.World.Player.Pos));
        Assert.Equal(Tile.StairsDown, runtime.World.Map.TileAt(Stairs(runtime.World.Map)));
    }

    [Fact]
    public void Generator_that_places_no_player_falls_back_and_reports()
    {
        ModRuntime runtime = Start(
            ("levels/generate.smolt", "generator({ generate: (level) => level.room(1, 1, 5, 5) })")
        );

        Assert.Equal(
            "The generator didn't place the player on a floor tile.",
            Assert.Single(runtime.Problems).Message
        );
        Assert.True(runtime.World.Map.IsWalkable(runtime.World.Player.Pos));
    }

    [Fact]
    public void Generator_without_stairs_falls_back_and_reports()
    {
        ModRuntime runtime = Start(
            (
                "levels/generate.smolt",
                "generator({ generate: (level) => { level.room(1, 1, 5, 5); level.placePlayer(Position(2, 2)) } })"
            )
        );

        Assert.Equal(
            "The generator didn't place stairs down on floor 1.",
            Assert.Single(runtime.Problems).Message
        );
    }

    [Fact]
    public void Fallback_floor_has_rooms_monsters_and_items()
    {
        ModRuntime runtime = Start(
            ("monsters/goblin.smolt", Goblin),
            ("items/potion.smolt", Potion)
        );

        Assert.NotEmpty(runtime.World.Monsters);
        Assert.NotEmpty(runtime.World.Items);
    }

    [Fact]
    public void Generator_change_applies_next_floor()
    {
        ModRuntime runtime = Start(("monsters/goblin.smolt", Goblin));
        World world = runtime.World;
        GameMap first = world.Map;

        runtime.Update("levels/generate.smolt", OneRoom);
        Assert.Same(first, world.Map);

        GoDown(world);

        Assert.Equal(2, world.Level);
        Assert.Equal(new Position(3, 3), world.Player.Pos);
    }

    [Fact]
    public void Floor_five_always_has_amulet()
    {
        ModRuntime runtime = Start(("levels/generate.smolt", OneRoom));
        World world = runtime.World;

        for (int i = 0; i < 4; i++)
            GoDown(world);

        Assert.Equal(5, world.Level);
        Item amulet = Assert.Single(world.Items, i => i.Kind == "amulet");
        Assert.True(world.Map.IsWalkable(amulet.Pos!.Value));
        Assert.False(world.PlayerTurn(new DescendCommand()));
    }

    [Fact]
    public void Enter_level_hook_raised()
    {
        ModRuntime runtime = Start(
            ("hooks/h.smolt", """on("enterLevel", (n, world) => print("floor " + n))""")
        );

        GoDown(runtime.World);

        Assert.Contains("floor 1", runtime.World.Log);
        Assert.Contains("floor 2", runtime.World.Log);
    }
}
