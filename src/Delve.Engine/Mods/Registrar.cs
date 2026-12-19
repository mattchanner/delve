using Smolt.Modules;
using Smolt.Runtime;

namespace Delve.Engine.Mods;

/// <summary>
/// The functions mods register content with: <c>monster</c>, <c>item</c>, <c>generator</c> and
/// <c>on</c>. It collects what one run of one file registers, between <see cref="Begin"/> and
/// <see cref="End"/>. Definitions are typed records Smolt builds from the script's maps,
/// refusing unknown keys and wrong types; the registrar checks only Delve's own ranges.
/// </summary>
public sealed class Registrar
{
    public static readonly IReadOnlyList<string> Events =
    [
        "kill",
        "enterLevel",
        "turn",
        "pickUp",
        "death",
    ];

    private Dictionary<string, MonsterKind> monsters = [];
    private Dictionary<string, ItemKind> items = [];
    private GeneratorKind? generator;
    private List<(string, ScriptValue)> hooks = [];

    /// <summary>The file running now, whose registrations are being collected.</summary>
    public string? CurrentFile { get; private set; }

    public void Begin(string file)
    {
        CurrentFile = file;
        monsters = [];
        items = [];
        generator = null;
        hooks = [];
    }

    public Registrations End()
    {
        CurrentFile = null;
        return new Registrations(monsters, items, generator, hooks);
    }

    /// <summary>What has been registered since Begin, without ending (for test worlds).</summary>
    internal Registrations Current =>
        new(
            new Dictionary<string, MonsterKind>(monsters),
            new Dictionary<string, ItemKind>(items),
            generator,
            [.. hooks]
        );

    /// <summary>monster(id, { glyph, hp, attack, speed, colour, act })</summary>
    public void Monster(string id, MonsterDefinition definition)
    {
        Loading("monster");
        string what = $"monster \"{id}\"";
        monsters[id] = new MonsterKind(
            id,
            Glyph(what, definition.Glyph),
            definition.Colour,
            Within(what, "hp", definition.Hp, 1, 999),
            Within(what, "attack", definition.Attack, 0, 999),
            Within(what, "speed", definition.Speed, 1, 3),
            definition.Act
        );
    }

    /// <summary>item(id, { name, glyph, colour, onUse, onPickUp })</summary>
    public void Item(string id, ItemDefinition definition)
    {
        Loading("item");
        items[id] = new ItemKind(
            id,
            definition.Name,
            Glyph($"item \"{id}\"", definition.Glyph),
            definition.Colour,
            definition.OnUse,
            definition.OnPickUp
        );
    }

    /// <summary>generator({ generate })</summary>
    public void Generator(GeneratorDefinition definition)
    {
        Loading("generator");
        generator = new GeneratorKind(definition.Generate);
    }

    /// <summary>on(event, handler)</summary>
    public void On(string evt, ScriptValue handler)
    {
        Loading("on");
        if (!Events.Contains(evt))
            throw new ScriptError(
                $"on: there's no event '{evt}'. Events: {string.Join(", ", Events)}."
            );
        if (!handler.IsCallable)
            throw new ScriptError(
                $"on: the handler for '{evt}' must be a function, not a value of type {handler.TypeName}."
            );
        hooks.Add((evt, handler));
    }

    // Registering is what a file does as it loads. A call from a function the game calls during
    // play would land in whichever file loaded last and outlive edits to the file that made it.
    private void Loading(string function)
    {
        if (CurrentFile == null)
            throw new ScriptError(
                $"{function} can only be called while a mod file loads, at its top level, not during play."
            );
    }

    // Smolt checks a definition's keys and types as it builds the record; the ranges are Delve's.
    private static string Glyph(string what, string glyph) =>
        glyph.Length == 1
            ? glyph
            : throw new ScriptError($"{what}: 'glyph' must be one character.");

    private static int Within(string what, string key, int value, int min, int max) =>
        value >= min && value <= max
            ? value
            : throw new ScriptError($"{what}: '{key}' must be from {min} to {max}.");
}
