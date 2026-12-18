namespace Delve.Engine;

/// <summary>What the world asks of its mods. The mod runtime answers; tests stand in for it.</summary>
public interface IModHooks
{
    /// <summary>Runs a monster's turn (its kind's <c>act</c>).</summary>
    void Act(Monster monster);

    /// <summary>Calls every hook registered for an event.</summary>
    void Raise(string evt, params object?[] args);

    /// <summary>Uses an item; true when it is used up.</summary>
    bool Use(Item item, Actor user);

    /// <summary>Runs an item's <c>onPickUp</c>.</summary>
    void PickedUp(Item item, Actor user);

    /// <summary>Makes a floor, ending with <see cref="World.BeginLevel"/>.</summary>
    void Generate(World world, int level);
}
