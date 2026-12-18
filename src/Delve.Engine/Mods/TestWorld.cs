namespace Delve.Engine.Mods;

/// <summary>The world <c>testWorld()</c> gives a mod's tests: a quiet room where nothing acts on its own.</summary>
internal sealed class TestWorld : IModHooks
{
    public static World Create(Registrations registrations)
    {
        Content content = new();
        content.Replace("(test)", registrations);
        World world = new(1, content, new TestWorld());
        world.Start();
        return world;
    }

    public void Act(Monster monster) { }

    public void Raise(string evt, params object?[] args) { }

    public bool Use(Item item, Actor user) => false;

    public void PickedUp(Item item, Actor user) { }

    public void Generate(World world, int level)
    {
        (GameMap map, Position player) = FallbackLevel.OpenRoom(20, 20);
        world.BeginLevel(map, player);
    }
}
