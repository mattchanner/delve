using Smolt.Modules;
using Smolt.Runtime;

namespace Delve.Engine;

/// <summary>
/// What a mod gives <c>monster(id, { ... })</c>. Smolt builds it from the map, refusing a key it
/// has no place for, so the editor completes the keys and types <c>act</c>'s parameters.
/// </summary>
public sealed record MonsterDefinition(
    [property: Doc("The one character it is drawn as.")] string Glyph,
    [property: Doc("Its health when it appears, from 1 to 999.")] int Hp,
    [property: Doc("Its colour's name, such as \"green\".")] string Colour = "white",
    [property: Doc("The damage its attacks do, from 0 to 999.")] int Attack = 0,
    [property: Doc("How many times it acts a turn, from 1 to 3.")] int Speed = 1,
    [property: Doc("Its turn: act(me, world). Without it, it stands still.")]
        Func<Monster, World, object?>? Act = null
);

/// <summary>What a mod gives <c>item(id, { ... })</c>.</summary>
public sealed record ItemDefinition(
    [property: Doc("Its name, as the game's messages say it.")] string Name,
    [property: Doc("The one character it is drawn as.")] string Glyph,
    [property: Doc("Its colour's name, such as \"green\".")] string Colour = "white",
    [property: Doc("Using it: onUse(item, user, world); returning true uses it up.")]
        Func<Item, Actor, World, bool?>? OnUse = null,
    [property: Doc("Picking it up: onPickUp(item, who, world).")]
        Action<Item, Actor, World>? OnPickUp = null
);

/// <summary>What a mod gives <c>generator({ ... })</c>.</summary>
public sealed record GeneratorDefinition(
    [property: Doc("Builds a floor: generate(level), placing the player and the stairs.")]
        Func<LevelBuilder, object?> Generate
);

/// <summary>A kind of monster, as a mod registers it with <c>monster(id, { ... })</c>.</summary>
public sealed record MonsterKind(
    string Id,
    string Glyph,
    string Colour,
    int MaxHp,
    int Attack,
    int Speed,
    Func<Monster, World, object?>? Act
);

/// <summary>A kind of item, as a mod registers it with <c>item(id, { ... })</c>.</summary>
public sealed record ItemKind(
    string Id,
    string Name,
    string Glyph,
    string Colour,
    Func<Item, Actor, World, bool?>? OnUse,
    Action<Item, Actor, World>? OnPickUp
);

/// <summary>The dungeon generator, as a mod registers it with <c>generator({ generate: ... })</c>.</summary>
public sealed record GeneratorKind(Func<LevelBuilder, object?> Generate);

/// <summary>Everything one mod file registered in one run of it.</summary>
public sealed record Registrations(
    IReadOnlyDictionary<string, MonsterKind> Monsters,
    IReadOnlyDictionary<string, ItemKind> Items,
    GeneratorKind? Generator,
    IReadOnlyList<(string Event, ScriptValue Handler)> Hooks
)
{
    public static Registrations Empty { get; } =
        new(new Dictionary<string, MonsterKind>(), new Dictionary<string, ItemKind>(), null, []);
}

/// <summary>
/// The kinds the game knows, by the file that registered them. A file's registrations replace
/// what it registered before. When two files register one id, the file loaded later wins, and
/// the earlier one's comes back if the later file stops registering it.
/// </summary>
public sealed class Content
{
    // In load order: a file keeps its place when it is replaced.
    private readonly List<(string File, Registrations Registrations)> files = [];

    public void Replace(string file, Registrations registrations)
    {
        int index = files.FindIndex(f => f.File == file);
        if (index >= 0)
            files[index] = (file, registrations);
        else
            files.Add((file, registrations));
    }

    /// <summary>Forgets what a file registered.</summary>
    public void Remove(string file) => files.RemoveAll(f => f.File == file);

    public MonsterKind? Monster(string id) => Latest(r => r.Monsters.GetValueOrDefault(id));

    public ItemKind? Item(string id) => Latest(r => r.Items.GetValueOrDefault(id));

    public GeneratorKind? Generator => Latest(r => r.Generator);

    /// <summary>The file that registered the monster kind in use, for reporting its errors.</summary>
    public string? FileOfMonster(string id) =>
        files.LastOrDefault(f => f.Registrations.Monsters.ContainsKey(id)).File;

    /// <summary>The file that registered the item kind in use.</summary>
    public string? FileOfItem(string id) =>
        files.LastOrDefault(f => f.Registrations.Items.ContainsKey(id)).File;

    /// <summary>The file that registered the generator in use.</summary>
    public string? FileOfGenerator =>
        files.LastOrDefault(f => f.Registrations.Generator != null).File;

    public IEnumerable<ScriptValue> HooksFor(string evt) =>
        files
            .SelectMany(f => f.Registrations.Hooks)
            .Where(h => h.Event == evt)
            .Select(h => h.Handler);

    /// <summary>The hooks for an event with the file each came from.</summary>
    public IEnumerable<(string File, ScriptValue Handler)> HooksWithFiles(string evt) =>
        files.SelectMany(f =>
            f.Registrations.Hooks.Where(h => h.Event == evt).Select(h => (f.File, h.Handler))
        );

    public IReadOnlyCollection<string> MonsterIds =>
        [.. files.SelectMany(f => f.Registrations.Monsters.Keys).Distinct()];

    public IReadOnlyCollection<string> ItemIds =>
        [.. files.SelectMany(f => f.Registrations.Items.Keys).Distinct()];

    private T? Latest<T>(Func<Registrations, T?> find)
        where T : class
    {
        for (int i = files.Count - 1; i >= 0; i--)
            if (find(files[i].Registrations) is T found)
                return found;
        return null;
    }
}
