using Delve.Engine;

namespace Delve.Tests;

/// <summary>Mods stood in for by C#: an open room, and whatever behaviour a test gives.</summary>
internal sealed class FakeHooks : IModHooks
{
    public List<string> Calls { get; } = [];
    public Action<Monster, World>? OnAct { get; set; }
    public Func<Item, Actor, bool> OnUse { get; set; } = (_, _) => true;
    public World? World { get; set; }

    public void Act(Monster monster)
    {
        Calls.Add("act " + monster.Kind);
        OnAct?.Invoke(monster, World!);
    }

    public void Raise(string evt, params object?[] args) => Calls.Add("raise " + evt);

    public bool Use(Item item, Actor user)
    {
        Calls.Add("use " + item.Kind);
        return OnUse(item, user);
    }

    public void PickedUp(Item item, Actor user) => Calls.Add("pickedUp " + item.Kind);

    public void Generate(World world, int level)
    {
        Calls.Add("generate " + level);
        GameMap map = FieldOfViewTests.OpenRoom(20, 20);
        map.SetTile(new Position(18, 18), Tile.StairsDown);
        world.BeginLevel(map, new Position(10, 10));
    }

    /// <summary>A started world in a 20 by 20 room, the player at (10, 10).</summary>
    public static (World World, FakeHooks Hooks) NewWorld(Content? content = null, int seed = 1)
    {
        FakeHooks hooks = new();
        content ??= new Content();
        content.Replace(
            "test.smolt",
            Registrations.Empty with
            {
                Monsters = new Dictionary<string, MonsterKind>
                {
                    ["goblin"] = new("goblin", "g", "green", 7, 2, 1, null),
                    ["bat"] = new("bat", "b", "brown", 2, 1, 2, null),
                },
                Items = new Dictionary<string, ItemKind>
                {
                    ["potion"] = new("potion", "potion", "!", "red", null, null),
                    ["amulet"] = new("amulet", "the Amulet", "\"", "yellow", null, null),
                },
            }
        );
        World world = new(seed, content, hooks);
        hooks.World = world;
        world.Start();
        return (world, hooks);
    }
}
