using Smolt.Modules;

namespace Delve.Engine;

/// <summary>
/// The player or a monster. Scripts read everything; they may set <see cref="Hp"/> (kept within
/// 0 and <see cref="MaxHp"/>) and keep their own data in <see cref="State"/>, but move actors
/// only through the world, which checks the map.
/// </summary>
public abstract class Actor
{
    private int hp;

    [Doc("Where it stands.")]
    public Position Pos { get; internal set; }

    [Doc("Its health; setting it keeps it from 0 to maxHp.")]
    public int Hp
    {
        get => Math.Min(hp, MaxHp);
        set => hp = Math.Clamp(value, 0, MaxHp);
    }

    public abstract int MaxHp { get; }
    public abstract int Attack { get; }
    public abstract string Glyph { get; }
    public abstract string Colour { get; }

    /// <summary>What messages call it: "goblin", or "you" for the player.</summary>
    public abstract string Name { get; }

    [Doc("Whether its health is gone.")]
    public bool IsDead => Hp <= 0;

    /// <summary>A map a mod may keep its own data in, kept across turns and reloads.</summary>
    [Doc("A map a mod may keep its own data in, kept across turns and reloads.")]
    public IDictionary<string, object?> State { get; } = new Dictionary<string, object?>();

    /// <summary>Who last hurt it, for kill hooks and the cause of death.</summary>
    internal Actor? LastHitBy { get; set; }

    /// <summary>Sets hp without the clamp to the current maximum, when made.</summary>
    internal void StartWith(int value) => hp = value;
}

/// <summary>You.</summary>
public sealed class Player : Actor
{
    public const int MaxInventory = 9;

    internal readonly List<Item> inventory = [];

    internal Player() => StartWith(MaxHp);

    public override int MaxHp => 20;
    public override int Attack => 3;
    public override string Glyph => "@";
    public override string Colour => "white";
    public override string Name => "you";

    /// <summary>What you carry, in the order picked up.</summary>
    [Doc("What you carry, in the order picked up.")]
    public IReadOnlyList<Item> Inventory => [.. inventory];
}

/// <summary>
/// A monster. Its stats are read from its kind's current definition each time, so editing the
/// kind changes monsters already on the map; a kind that is no longer registered leaves its
/// monsters idle, with the stats it last had.
/// </summary>
public sealed class Monster : Actor
{
    private readonly Content content;
    private MonsterKind last;

    internal Monster(MonsterKind kind, Content content, Position pos)
    {
        this.content = content;
        last = kind;
        Pos = pos;
        StartWith(kind.MaxHp);
    }

    [Doc("The id it was registered with, such as \"goblin\".")]
    public string Kind => last.Id;

    /// <summary>The kind's definition now, or null when no mod registers it any more.</summary>
    internal MonsterKind? Definition
    {
        get
        {
            MonsterKind? now = content.Monster(last.Id);
            if (now != null)
                last = now;
            return now;
        }
    }

    private MonsterKind Current => Definition ?? last;

    public override int MaxHp => Current.MaxHp;
    public override int Attack => Current.Attack;

    [Doc("How many times it acts each turn, from 1 to 3.")]
    public int Speed => Current.Speed;
    public override string Glyph => Current.Glyph;
    public override string Colour => Current.Colour;
    public override string Name => last.Id;
}

/// <summary>An item on the floor or carried; its name and look come from its kind.</summary>
public sealed class Item
{
    private readonly Content content;

    internal Item(string kind, Content content, Position? pos)
    {
        Kind = kind;
        this.content = content;
        Pos = pos;
    }

    public string Kind { get; }

    /// <summary>Where it lies, or nil when someone carries it.</summary>
    public Position? Pos { get; internal set; }

    public string Name => content.Item(Kind)?.Name ?? Kind;
    public string Glyph => content.Item(Kind)?.Glyph ?? "?";
    public string Colour => content.Item(Kind)?.Colour ?? "";

    /// <summary>A map a mod may keep its own data in.</summary>
    public IDictionary<string, object?> State { get; } = new Dictionary<string, object?>();
}

/// <summary>What the player does on their turn.</summary>
public abstract record PlayerCommand;

public sealed record MoveCommand(Direction Direction) : PlayerCommand;

public sealed record WaitCommand : PlayerCommand;

public sealed record PickUpCommand : PlayerCommand;

/// <summary>Uses the item in an inventory slot, from 1.</summary>
public sealed record UseCommand(int Slot) : PlayerCommand;

public sealed record DescendCommand : PlayerCommand;
