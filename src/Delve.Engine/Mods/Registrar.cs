using Smolt.Modules;
using Smolt.Runtime;

namespace Delve.Engine.Mods;

/// <summary>
/// The functions mods register content with: <c>monster</c>, <c>item</c>, <c>generator</c> and
/// <c>on</c>. It collects what one run of one file registers, between <see cref="Begin"/> and
/// <see cref="End"/>, and checks each definition's keys and values itself, since Smolt ignores
/// keys a host type has no place for (see docs/findings.md).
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

    private static readonly string[] MonsterKeys =
    [
        "glyph",
        "colour",
        "hp",
        "attack",
        "speed",
        "act",
    ];
    private static readonly string[] ItemKeys = ["name", "glyph", "colour", "onUse", "onPickUp"];
    private static readonly string[] GeneratorKeys = ["generate"];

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
    public void Monster(string id, IDictionary<string, object?> definition)
    {
        Loading("monster");
        Definition d = new($"monster \"{id}\"", definition, MonsterKeys);
        monsters[id] = new MonsterKind(
            id,
            d.Glyph("glyph"),
            d.Text("colour", required: false) ?? "white",
            d.Number("hp", 1, 999) ?? 1,
            d.Number("attack", 0, 999, required: false) ?? 0,
            d.Number("speed", 1, 3, required: false) ?? 1,
            d.Function("act")
        );
    }

    /// <summary>item(id, { name, glyph, colour, onUse, onPickUp })</summary>
    public void Item(string id, IDictionary<string, object?> definition)
    {
        Loading("item");
        Definition d = new($"item \"{id}\"", definition, ItemKeys);
        items[id] = new ItemKind(
            id,
            d.Text("name", required: true)!,
            d.Glyph("glyph"),
            d.Text("colour", required: false) ?? "white",
            d.Function("onUse"),
            d.Function("onPickUp")
        );
    }

    /// <summary>generator({ generate })</summary>
    public void Generator(IDictionary<string, object?> definition)
    {
        Loading("generator");
        Definition d = new("generator", definition, GeneratorKeys);
        generator = new GeneratorKind(d.Function("generate", required: true)!);
    }

    /// <summary>on(event, handler)</summary>
    public void On(string evt, ScriptValue handler)
    {
        Loading("on");
        if (!Events.Contains(evt))
            throw new ScriptError(
                $"on: there's no event '{evt}'. Events: {string.Join(", ", Events)}."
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

    // One definition map being read, with messages naming what it defines.
    private sealed class Definition
    {
        private readonly string what;
        private readonly IDictionary<string, object?> values;

        public Definition(string what, IDictionary<string, object?> values, string[] keys)
        {
            this.what = what;
            this.values = values;
            foreach (string key in values.Keys)
                if (!keys.Contains(key))
                    throw new ScriptError(
                        $"{what} has no key '{key}'. Keys: {string.Join(", ", keys)}."
                    );
        }

        public string? Text(string key, bool required)
        {
            object? value = Get(key, required);
            return value switch
            {
                null => null,
                string text => text,
                _ => throw Wrong(key, "a string", value),
            };
        }

        public string Glyph(string key)
        {
            string text = Text(key, required: true)!;
            if (text.Length != 1)
                throw new ScriptError($"{what}: '{key}' must be one character.");
            return text;
        }

        public int? Number(string key, int min, int max, bool required = true)
        {
            object? value = Get(key, required);
            if (value == null)
                return null;
            double number = value switch
            {
                decimal d => (double)d,
                double d => d,
                int i => i,
                long l => l,
                _ => throw Wrong(key, "a number", value),
            };
            if (number != Math.Floor(number) || number < min || number > max)
                throw new ScriptError($"{what}: '{key}' must be from {min} to {max}.");
            return (int)number;
        }

        public ScriptValue? Function(string key, bool required = false)
        {
            object? value = Get(key, required);
            return value switch
            {
                null => null,
                ScriptValue function => function,
                _ => throw Wrong(key, "a function", value),
            };
        }

        private object? Get(string key, bool required)
        {
            values.TryGetValue(key, out object? value);
            if (value == null && required)
                throw new ScriptError($"{what} needs '{key}'.");
            return value;
        }

        private ScriptError Wrong(string key, string wanted, object value) =>
            new($"{what}: '{key}' must be {wanted}, not {Describe(value)}.");

        private static string Describe(object value) =>
            value switch
            {
                string => "a string",
                decimal or double or int or long => "a number",
                bool => "a boolean",
                IDictionary<string, object?> => "a map",
                System.Collections.IList => "a list",
                ScriptValue => "a function or object",
                _ => "an object",
            };
    }
}
