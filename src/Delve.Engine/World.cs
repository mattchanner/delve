using Smolt.Modules;

namespace Delve.Engine;

/// <summary>
/// The game: the floor, who and what is on it, and the turn loop. Its public members are what
/// mods call (as <c>world.spawnAt(...)</c> and so on); the engine's own controls are internal, so
/// a script can't reach them.
/// </summary>
public sealed class World
{
    public const int LastLevel = 5;
    public const int SightRadius = 8;
    private const int LogLength = 100;

    private readonly IModHooks hooks;
    private readonly List<Monster> monsters = [];
    private readonly List<Item> items = [];
    private readonly List<string> log = [];

    public World(int seed, Content content, IModHooks hooks)
    {
        Seed = seed;
        Content = content;
        this.hooks = hooks;
        Random = new GameRandom(seed);
    }

    internal Content Content { get; }

    [Doc("The seed this run started from.")]
    public int Seed { get; }

    [Doc("You.")]
    public Player Player { get; } = new();

    [Doc("Which floor this is, from 1 to 5.")]
    public int Level { get; private set; }

    [Doc("The floor's tiles: tileAt(pos), isWalkable(pos), isVisible(pos), width and height.")]
    public GameMap Map { get; private set; } = new(1, 1);

    [Doc("How many turns have passed.")]
    public int Turn { get; private set; }

    [Doc(
        "The run's random numbers: int(min, max), chance(p), pick(list). Use these, so a run replays from its seed."
    )]
    public GameRandom Random { get; }

    /// <summary>The living monsters on this floor, in the order they came.</summary>
    [Doc("The living monsters on this floor.")]
    public IReadOnlyList<Monster> Monsters => [.. monsters.Where(m => !m.IsDead)];

    /// <summary>The items lying on this floor.</summary>
    [Doc("The items lying on this floor.")]
    public IReadOnlyList<Item> Items => [.. items];

    /// <summary>The messages so far, oldest first (the last 100).</summary>
    [Doc("The messages so far, oldest first.")]
    public IReadOnlyList<string> Log => [.. log];

    public bool IsOver { get; private set; }
    public bool Won { get; private set; }
    public string? DeathCause { get; private set; }

    // --- What mods call ------------------------------------------------------------------------

    /// <summary>Adds a line to the message log.</summary>
    [Doc("Adds a line to the message log.")]
    public void Message(string text)
    {
        log.Add(text);
        if (log.Count > LogLength)
            log.RemoveAt(0);
    }

    /// <summary>Makes a monster of a registered kind on a free floor tile, or nil.</summary>
    [Doc("Makes a monster of a registered kind on a free floor tile; nil if it can't.")]
    public Monster? SpawnAt(string kind, Position at)
    {
        MonsterKind? definition = Content.Monster(kind);
        if (definition == null || !IsFree(at))
            return null;
        Monster monster = new(definition, Content, at);
        monsters.Add(monster);
        return monster;
    }

    /// <summary>Makes a monster on the nearest free tile to an actor (within 5), or nil.</summary>
    [Doc("Makes a monster on the nearest free tile to an actor; nil if there's no room.")]
    public Monster? SpawnNear(string kind, Actor near)
    {
        for (int radius = 1; radius <= 5; radius++)
        {
            List<Position> free = [.. Ring(near.Pos, radius).Where(IsFree)];
            if (free.Count > 0)
                return SpawnAt(kind, Random.Choose(free));
        }
        return null;
    }

    /// <summary>Puts an item of a registered kind on a walkable tile, or nil.</summary>
    [Doc("Puts an item of a registered kind on a floor tile; nil if it can't.")]
    public Item? PlaceItem(string kind, Position at)
    {
        if (Content.Item(kind) == null || !Map.IsWalkable(at))
            return null;
        Item item = new(kind, Content, at);
        items.Add(item);
        return item;
    }

    /// <summary>Steps an actor one tile; false (and nothing moves) into a wall or another actor.</summary>
    [Doc("Steps an actor one tile; false into a wall or another actor.")]
    public bool Move(Actor actor, Direction direction) =>
        StepTo(actor, actor.Pos.Step(direction), false);

    /// <summary>Steps one tile ignoring walls, staying on the map and off other actors.</summary>
    [Doc("Steps one tile, through walls if need be; false off the map or into another actor.")]
    public bool MoveThrough(Actor actor, Direction direction) =>
        StepTo(actor, actor.Pos.Step(direction), true);

    /// <summary>Steps towards a place, going round something in the way when it can.</summary>
    [Doc("Steps an actor towards a place, going round something in the way; false if it can't.")]
    public bool MoveTowards(Actor actor, Position target) =>
        StepBy(actor, step => Squared(step, target) < Squared(actor.Pos, target), target, true);

    /// <summary>Steps away from a place, as far as it can get in one step.</summary>
    [Doc("Steps an actor away from a place; false if it can't.")]
    public bool MoveAway(Actor actor, Position from) =>
        StepBy(actor, step => Squared(step, from) > Squared(actor.Pos, from), from, false);

    /// <summary>Moves an actor straight to a free walkable tile (a scroll of teleport).</summary>
    [Doc("Moves an actor straight to a free floor tile; false if it isn't one.")]
    public bool Teleport(Actor actor, Position to)
    {
        if (!IsFree(to))
            return false;
        actor.Pos = to;
        return true;
    }

    /// <summary>
    /// One actor hits another: <paramref name="damage"/>, or 1 to the attacker's attack at random.
    /// Returns the damage dealt.
    /// </summary>
    [Doc(
        "One actor hits another, for damage or 1 to its attack at random. Returns the damage dealt."
    )]
    public int Attack(Actor attacker, Actor target, int? damage = null)
    {
        if (attacker.IsDead || target.IsDead)
            return 0;
        int dealt = Math.Max(
            0,
            damage ?? (attacker.Attack <= 0 ? 0 : Random.Int(1, attacker.Attack))
        );
        target.Hp -= dealt;
        target.LastHitBy = attacker;
        string verb = attacker is Player ? "hit" : "hits";
        Message($"{Capitalised(Describe(attacker))} {verb} {Describe(target)} ({dealt}).");
        return dealt;
    }

    /// <summary>The living monsters within a distance of a place, nearest first.</summary>
    [Doc("The living monsters within a distance of a place, nearest first.")]
    public IReadOnlyList<Monster> MonstersNear(Position pos, int radius) =>
        [
            .. monsters
                .Where(m => !m.IsDead && m.Pos.DistanceTo(pos) <= radius)
                .OrderBy(m => m.Pos.DistanceTo(pos)),
        ];

    [Doc("The items lying at a place.")]
    public IReadOnlyList<Item> ItemsAt(Position pos) => [.. items.Where(i => i.Pos == pos)];

    /// <summary>Whether an actor has a clear line to a place within sight.</summary>
    [Doc("Whether an actor has a clear line to a place within sight (8 tiles).")]
    public bool CanSee(Actor actor, Position pos)
    {
        if (actor is Player)
            return Map.IsVisible(pos);
        if (actor.Pos.DistanceTo(pos) > SightRadius)
            return false;
        return Line(actor.Pos, pos).SkipLast(1).All(Map.IsTransparent);
    }

    /// <summary>The player or living monster standing there, or nil.</summary>
    [Doc("The player or monster standing at a place, or nil.")]
    public Actor? ActorAt(Position pos) =>
        Player.Pos == pos && !Player.IsDead
            ? Player
            : monsters.FirstOrDefault(m => !m.IsDead && m.Pos == pos);

    // --- What the engine calls -----------------------------------------------------------------

    /// <summary>Starts the run on floor 1.</summary>
    internal void Start()
    {
        Level = 1;
        hooks.Generate(this, Level);
        hooks.Raise("enterLevel", Level);
    }

    /// <summary>Replaces the floor: no monsters or items yet, the player placed, sight worked out.</summary>
    internal void BeginLevel(GameMap map, Position playerAt)
    {
        Map = map;
        monsters.Clear();
        items.Clear();
        Player.Pos = playerAt;
        FieldOfView.Compute(Map, Player.Pos, SightRadius);
    }

    /// <summary>The player's turn and, when it took time, every monster's; false when nothing happened.</summary>
    internal bool PlayerTurn(PlayerCommand command)
    {
        if (IsOver)
            return false;
        if (Player.IsDead)
        {
            // Killed outside a monster's turn (a hook or the console): that ends it, not the command.
            Sweep();
            return true;
        }
        bool took = command switch
        {
            MoveCommand move => PlayerMove(move.Direction),
            WaitCommand => true,
            PickUpCommand => PickUp(),
            UseCommand use => Use(use.Slot),
            DescendCommand => Descend(),
            _ => false,
        };
        if (!took)
            return false;
        if (!IsOver)
        {
            Sweep();
            RunMonsters();
        }
        Sweep();
        if (!IsOver)
        {
            FieldOfView.Compute(Map, Player.Pos, SightRadius);
            Turn++;
            hooks.Raise("turn", Turn);
            Sweep();
        }
        return true;
    }

    private bool PlayerMove(Direction direction)
    {
        Position to = Player.Pos.Step(direction);
        if (ActorAt(to) is Monster monster)
        {
            Attack(Player, monster);
            return true;
        }
        return Move(Player, direction);
    }

    private bool PickUp()
    {
        Item? item = items.FirstOrDefault(i => i.Pos == Player.Pos);
        if (item == null)
        {
            Message("There is nothing here.");
            return false;
        }
        if (Player.inventory.Count >= Player.MaxInventory)
        {
            Message("You can't carry any more.");
            return false;
        }
        items.Remove(item);
        item.Pos = null;
        Player.inventory.Add(item);
        Message($"You pick up {item.Name}.");
        hooks.PickedUp(item, Player);
        hooks.Raise("pickUp", item, Player);
        if (item.Kind == "amulet")
        {
            Won = true;
            IsOver = true;
            Message("You have the amulet. You win!");
        }
        return true;
    }

    private bool Use(int slot)
    {
        if (slot < 1 || slot > Player.inventory.Count)
            return false;
        Item item = Player.inventory[slot - 1];
        if (hooks.Use(item, Player))
            Player.inventory.Remove(item);
        return true;
    }

    private bool Descend()
    {
        if (Map.TileAt(Player.Pos) != Tile.StairsDown || Level >= LastLevel)
        {
            Message("There are no stairs down here.");
            return false;
        }
        Level++;
        hooks.Generate(this, Level);
        Message($"You go down to floor {Level}.");
        hooks.Raise("enterLevel", Level);
        return true;
    }

    private void RunMonsters()
    {
        foreach (Monster monster in monsters.ToArray())
        {
            MonsterKind? kind = monster.Definition;
            if (kind == null)
                continue;
            for (int i = 0; i < kind.Speed && !monster.IsDead && !IsOver; i++)
            {
                hooks.Act(monster);
                if (Player.IsDead)
                    Sweep();
            }
            if (IsOver)
                return;
        }
    }

    /// <summary>Removes the dead (raising "kill"), and ends the game if the player is one.</summary>
    internal void Sweep()
    {
        foreach (Monster dead in monsters.Where(m => m.IsDead).ToArray())
        {
            monsters.Remove(dead);
            Message($"{Capitalised(Describe(dead))} dies.");
            hooks.Raise("kill", dead, dead.LastHitBy);
        }
        if (Player.IsDead && !IsOver)
        {
            IsOver = true;
            DeathCause = Player.LastHitBy is Monster killer
                ? $"Killed by a {killer.Name}."
                : "Died.";
            Message("You die.");
            hooks.Raise("death", Player);
        }
    }

    private bool IsFree(Position pos) => Map.IsWalkable(pos) && ActorAt(pos) == null;

    private bool StepTo(Actor actor, Position to, bool throughWalls)
    {
        if (!Map.InBounds(to) || (!throughWalls && !Map.IsWalkable(to)) || ActorAt(to) != null)
            return false;
        actor.Pos = to;
        return true;
    }

    // Tries the direct step first, then its neighbours, taking the first that helps.
    private bool StepBy(Actor actor, Func<Position, bool> helps, Position other, bool towards)
    {
        Direction direct = towards ? actor.Pos.DirectionTo(other) : other.DirectionTo(actor.Pos);
        if (actor.Pos == other)
            direct = Direction.North;
        int d = (int)direct;
        foreach (int turn in new[] { 0, 1, -1, 2, -2 })
        {
            Direction direction = (Direction)(((d + turn) % 8 + 8) % 8);
            Position step = actor.Pos.Step(direction);
            if (helps(step) && StepTo(actor, step, false))
                return true;
        }
        return false;
    }

    private static int Squared(Position a, Position b) =>
        (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);

    private static IEnumerable<Position> Ring(Position centre, int radius)
    {
        for (int y = -radius; y <= radius; y++)
        for (int x = -radius; x <= radius; x++)
            if (Math.Max(Math.Abs(x), Math.Abs(y)) == radius)
                yield return new Position(centre.X + x, centre.Y + y);
    }

    // The cells from one place to another, not including the start (Bresenham).
    private static IEnumerable<Position> Line(Position from, Position to)
    {
        int dx = Math.Abs(to.X - from.X),
            sx = Math.Sign(to.X - from.X);
        int dy = -Math.Abs(to.Y - from.Y),
            sy = Math.Sign(to.Y - from.Y);
        int error = dx + dy;
        (int x, int y) = (from.X, from.Y);
        while ((x, y) != (to.X, to.Y))
        {
            int twice = 2 * error;
            if (twice >= dy)
            {
                error += dy;
                x += sx;
            }
            if (twice <= dx)
            {
                error += dx;
                y += sy;
            }
            yield return new Position(x, y);
        }
    }

    private static string Describe(Actor actor) => actor is Player ? "you" : "the " + actor.Name;

    private static string Capitalised(string text) => char.ToUpperInvariant(text[0]) + text[1..];
}
