using Smolt.Runtime;

namespace Delve.Engine;

/// <summary>A kind of monster, as a mod registers it with <c>monster(id, { ... })</c>.</summary>
public sealed record MonsterKind(
    string Id,
    string Glyph,
    string Colour,
    int MaxHp,
    int Attack,
    int Speed,
    ScriptValue? Act
);

/// <summary>A kind of item, as a mod registers it with <c>item(id, { ... })</c>.</summary>
public sealed record ItemKind(
    string Id,
    string Name,
    string Glyph,
    string Colour,
    ScriptValue? OnUse,
    ScriptValue? OnPickUp
);

/// <summary>The dungeon generator, as a mod registers it with <c>generator({ generate: ... })</c>.</summary>
public sealed record GeneratorKind(ScriptValue Generate);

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
