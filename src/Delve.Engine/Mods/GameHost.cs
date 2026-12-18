using Smolt;
using Smolt.Runtime;

namespace Delve.Engine.Mods;

/// <summary>
/// How Delve sets up Smolt for mods: the one place that decides what a mod can reach. The game,
/// the editor's help and <c>smolt-host.json</c> all use it, so what the editor completes is
/// exactly what a run allows.
/// </summary>
public static class GameHost
{
    /// <summary>The most loop passes and calls one script call may make.</summary>
    public const long MaxSteps = 200_000;

    /// <summary>The most bytes one script call may allocate (64 MB).</summary>
    public const long MaxMemory = 64L * 1024 * 1024;

    private static readonly string[] Withheld = ["Random", "sleep", "input"];

    public static void Configure(SmoltLang smolt, Registrar registrar)
    {
        // The safe built-ins, less Random (a run must replay from its seed, so mods use
        // world.random) and those that wait: in a browser sleep spins without counting steps, so
        // no limit could stop it, and there is nothing for input to read.
        smolt.UseBuiltins(Builtins.Safe.Where(name => !Withheld.Contains(name)));
        smolt.Imports = ImportPolicy.Scripts;
        smolt.MaxSteps = MaxSteps;
        smolt.MaxMemory = MaxMemory;

        smolt.AddType<Position>();
        smolt.AddType<Direction>();
        smolt.AddType<Tile>();
        smolt.AddType<World>();
        smolt.AddType<Actor>();
        smolt.AddType<Player>();
        smolt.AddType<Monster>();
        smolt.AddType<Item>();
        smolt.AddType<GameRandom>();
        smolt.AddType<LevelBuilder>();
        smolt.AddType<GameMap>();

        smolt.SetGlobal(
            "monster",
            (Action<string, IDictionary<string, object?>>)registrar.Monster,
            "Registers a kind of monster: monster(\"goblin\", { glyph: \"g\", hp: 7, attack: 2, act: (me, world) => ... })."
        );
        smolt.SetGlobal(
            "item",
            (Action<string, IDictionary<string, object?>>)registrar.Item,
            "Registers a kind of item: item(\"potion\", { name: \"potion\", glyph: \"!\", onUse: (item, user, world) => true })."
        );
        smolt.SetGlobal(
            "generator",
            (Action<IDictionary<string, object?>>)registrar.Generator,
            "Registers the dungeon generator: generator({ generate: (level) => ... })."
        );
        smolt.SetGlobal(
            "on",
            (Action<string, ScriptValue>)registrar.On,
            "Calls a function when something happens, with the event's values and then the world: kill(monster, killer, world), enterLevel(number, world), turn(number, world), pickUp(item, who, world), death(player, world)."
        );
        smolt.SetGlobal(
            "testWorld",
            (Func<World>)(() => TestWorld.Create(registrar.Current)),
            "A small world for a mod's tests: an open 20 by 20 room, the player at (10, 10), knowing the kinds this file registered."
        );
    }
}
