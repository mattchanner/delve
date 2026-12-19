using System.Text;
using System.Text.RegularExpressions;
using Smolt;
using Smolt.Runtime;

namespace Delve.Engine.Mods;

/// <summary>
/// Runs the mod files in one <see cref="SmoltLang"/> and answers the world's questions with
/// them. Each file is a host script imported on its own (so each has its own globals and two
/// files' helpers never collide), registering content through the <see cref="Registrar"/>. An
/// edit that doesn't compile changes nothing; one that fails as it runs keeps the file's
/// previous registrations. Errors while the game calls a mod are reported, never thrown.
/// </summary>
public sealed class ModRuntime : IModHooks
{
    private const string LibraryFolder = "lib/";

    private readonly SmoltLang smolt;
    private readonly Registrar registrar = new();
    private readonly Dictionary<string, string> sources = [];
    private readonly List<string> order = [];
    private readonly Dictionary<string, List<ModProblem>> problems = [];
    private readonly HashSet<string> loggedThisTurn = [];
    private int loggedTurn = -1;
    private StringBuilder? consoleOutput;

    // What console entries registered this run, as one pseudo-file loaded after every file.
    private const string ConsoleFile = "(console)";
    private Registrations console = Registrations.Empty;

    // The functions that failed this turn, not called again until the next: a runaway act costs
    // the step limit once a turn, not once for every monster of its kind.
    private readonly HashSet<object> failedThisTurn = new(ReferenceEqualityComparer.Instance);
    private int failedTurn = -1;
    private World? world;

    // Whether the last Call reported an error instead of returning.
    private bool lastCallFailed;

    public ModRuntime(IReadOnlyDictionary<string, string> files)
    {
        smolt = new SmoltLang(new LineWriter(Printed), TextWriter.Null);
        GameHost.Configure(smolt, registrar);
        Content.Replace("(engine)", EngineContent);
        foreach (
            string path in files.Keys.Order(StringComparer.Ordinal).OrderBy(p => !IsLibrary(p))
        )
        {
            sources[path] = files[path];
            order.Add(path);
        }
        foreach (string path in order)
            Load(path);
    }

    // What the game needs whatever the mods do: the amulet that wins it. A mod may replace it.
    private static readonly Registrations EngineContent = Registrations.Empty with
    {
        Items = new Dictionary<string, ItemKind>
        {
            ["amulet"] = new("amulet", "the Amulet of Delve", "\"", "yellow", null, null),
        },
    };

    /// <summary>The kinds the mods registered.</summary>
    public Content Content { get; } = new();

    /// <summary>The game being played; set by <see cref="NewGame"/>.</summary>
    public World World =>
        world ?? throw new InvalidOperationException("There's no game yet: call NewGame.");

    /// <summary>The mod files in load order: lib/ first, then by path.</summary>
    public IReadOnlyList<string> Files => [.. order];

    /// <summary>Everything wrong with the mods now, by file in load order.</summary>
    public IReadOnlyList<ModProblem> Problems =>
        [.. order.SelectMany(path => problems.GetValueOrDefault(path) ?? [])];

    /// <summary>A file's text as last given, live or not.</summary>
    public string Source(string path) => sources[path];

    /// <summary>Starts a new run from a seed with the mods as they are.</summary>
    public void NewGame(int seed)
    {
        console = Registrations.Empty;
        Content.Remove(ConsoleFile);
        world = new World(seed, Content, this);
        world.Start();
    }

    /// <summary>
    /// Takes a new version of a file (or a new file). When it compiles, it runs, and so does every
    /// file importing it when it is a library. Returns the file's problems now, empty when it is live.
    /// </summary>
    public IReadOnlyList<ModProblem> Update(string path, string source)
    {
        if (!sources.ContainsKey(path))
        {
            if (IsLibrary(path))
                order.Insert(order.Count(IsLibrary), path);
            else
                order.Add(path);
        }
        sources[path] = source;
        if (Load(path) && IsLibrary(path))
        {
            Regex imports = new($"""import\s+"{Regex.Escape(ModuleName(path))}(\.smolt)?"\s""");
            foreach (
                string importer in order.Where(p => p != path && imports.IsMatch(sources[p] + "\n"))
            )
                Load(importer);
        }
        return problems.GetValueOrDefault(path) ?? [];
    }

    /// <summary>
    /// Runs a console entry against the live game (<c>world</c> and <c>player</c> in scope), and
    /// returns what it printed: a bare expression's value, or the error.
    /// </summary>
    public string Evaluate(string entry)
    {
        if (world != null)
        {
            smolt.SetGlobal("world", world);
            smolt.SetGlobal("player", world.Player);
        }
        consoleOutput = new StringBuilder();
        smolt.ShowExpressionValues = true;
        try
        {
            registrar.Begin(ConsoleFile);
            smolt.Run(entry);
            Registrations made = registrar.End();
            if (!smolt.HasError && !smolt.HasRuntimeError && !IsEmpty(made))
            {
                console = Merged(console, made);
                SetConsole();
            }
            world?.Sweep();
            foreach (Diagnostic diagnostic in smolt.Diagnostics.Where(d => !d.IsWarning))
                consoleOutput.AppendLine(diagnostic.ToString());
            return consoleOutput.ToString();
        }
        finally
        {
            smolt.ShowExpressionValues = false;
            consoleOutput = null;
        }
    }

    // --- What the world asks -------------------------------------------------------------------

    public void Act(Monster monster)
    {
        if (monster.Definition?.Act is { } act)
            Call(Content.FileOfMonster(monster.Kind), act, () => act(monster, World));
    }

    public void Raise(string evt, params object?[] args)
    {
        foreach ((string file, ScriptValue handler) in Content.HooksWithFiles(evt).ToArray())
            Call(file, handler, () => smolt.Call(handler, [.. args, World]));
    }

    public bool Use(Item item, Actor user)
    {
        if (Content.Item(item.Kind)?.OnUse is not { } onUse)
        {
            World.Message($"You can't use the {item.Name}.");
            return false;
        }
        return Call(Content.FileOfItem(item.Kind), onUse, () => onUse(item, user, World)) is true;
    }

    public void PickedUp(Item item, Actor user)
    {
        if (Content.Item(item.Kind)?.OnPickUp is { } onPickUp)
            Call(Content.FileOfItem(item.Kind), onPickUp, () =>
            {
                onPickUp(item, user, World);
                return null;
            });
    }

    public void Generate(World world, int level)
    {
        LevelBuilder? built = null;
        if (Content.Generator is { } generator)
        {
            LevelBuilder builder = new(level, world.Random);
            string file = Content.FileOfGenerator ?? "?";
            Call(file, generator.Generate, () => generator.Generate(builder));
            builder.Built = true;
            string? invalid = lastCallFailed ? null : Invalid(builder);
            if (invalid != null)
                Report(new ModProblem(file, 0, 0, invalid, [], true));
            else if (!lastCallFailed)
                built = builder;
        }
        if (built == null)
        {
            built = new LevelBuilder(level, world.Random);
            FallbackLevel.Build(built, Content.MonsterIds, Content.ItemIds);
        }

        world.BeginLevel(built.Map, built.Player!.Value);
        foreach ((string kind, Position at) in built.spawns)
            world.SpawnAt(kind, at);
        foreach ((string kind, Position at) in built.placedItems)
            world.PlaceItem(kind, at);
        if (level == World.LastLevel && !world.Items.Any(i => i.Kind == "amulet"))
            PlaceAmulet(world);
    }

    private static string? Invalid(LevelBuilder level)
    {
        if (level.Player is not { } player || !level.Map.IsWalkable(player))
            return "The generator didn't place the player on a floor tile.";
        if (level.Number < World.LastLevel && !HasStairs(level.Map))
            return $"The generator didn't place stairs down on floor {level.Number}.";
        return null;
    }

    private static bool HasStairs(GameMap map)
    {
        for (int y = 0; y < map.Height; y++)
        for (int x = 0; x < map.Width; x++)
            if (map.TileAt(new Position(x, y)) == Tile.StairsDown)
                return true;
        return false;
    }

    // Somewhere walkable away from the player, preferring further away.
    private static void PlaceAmulet(World world)
    {
        List<Position> floor = [];
        for (int y = 0; y < world.Map.Height; y++)
        for (int x = 0; x < world.Map.Width; x++)
            if (world.Map.IsWalkable(new Position(x, y)) && new Position(x, y) != world.Player.Pos)
                floor.Add(new Position(x, y));
        if (floor.Count == 0)
            return;
        int far = floor.Max(p => p.DistanceTo(world.Player.Pos));
        world.PlaceItem(
            "amulet",
            world.Random.Choose([.. floor.Where(p => p.DistanceTo(world.Player.Pos) >= far / 2)])
        );
    }

    // --- Running files -------------------------------------------------------------------------

    // Compiles and runs one file; true when it is live now.
    private bool Load(string path)
    {
        string source = sources[path];
        SmoltScript script = SmoltLang.Compile(source, FullPath(path));
        List<ModProblem> errors =
        [
            .. script.Diagnostics.Where(d => !d.IsWarning).Select(d => ProblemOf(d, path)),
        ];
        if (errors.Count > 0)
        {
            problems[path] = errors;
            return false;
        }

        smolt.AddScript(ModuleName(path), source);
        registrar.Begin(path);
        smolt.Run($"import \"{ModuleName(path)}\" as __mod");
        Registrations registrations = registrar.End();
        List<ModProblem> failed =
        [
            .. smolt.Diagnostics.Where(d => !d.IsWarning).Select(d => ProblemOf(d, path)),
        ];
        if (failed.Count > 0)
        {
            problems[path] = failed;
            return false;
        }
        Content.Replace(path, registrations);
        GiveWayTo(registrations);
        problems.Remove(path);
        return true;
    }

    // The console's registrations, after every file's.
    private void SetConsole()
    {
        Content.Remove(ConsoleFile);
        if (!IsEmpty(console))
            Content.Replace(ConsoleFile, console);
    }

    // A file loaded after a console entry is the newer definition of what it registers.
    private void GiveWayTo(Registrations file)
    {
        if (IsEmpty(console))
            return;
        console = new Registrations(
            console.Monsters.Where(m => !file.Monsters.ContainsKey(m.Key)).ToDictionary(),
            console.Items.Where(i => !file.Items.ContainsKey(i.Key)).ToDictionary(),
            file.Generator == null ? console.Generator : null,
            console.Hooks
        );
        SetConsole();
    }

    private static Registrations Merged(Registrations old, Registrations made) =>
        new(
            old.Monsters.Concat(made.Monsters)
                .GroupBy(m => m.Key)
                .ToDictionary(g => g.Key, g => g.Last().Value),
            old.Items.Concat(made.Items)
                .GroupBy(i => i.Key)
                .ToDictionary(g => g.Key, g => g.Last().Value),
            made.Generator ?? old.Generator,
            [.. old.Hooks, .. made.Hooks]
        );

    // Calls a mod's function for the game; an error is reported on the file, and gives nil.
    // The function is a hook's ScriptValue or a definition's delegate, which Smolt runs as it
    // would smolt.Call: with the limits, and failing with a ScriptException. It is the key for
    // not calling a failed function again this turn.
    private object? Call(string? file, object function, Func<object?> call)
    {
        lastCallFailed = true;
        int turn = world?.Turn ?? -1;
        if (turn != failedTurn)
        {
            failedThisTurn.Clear();
            failedTurn = turn;
        }
        if (failedThisTurn.Contains(function))
            return null;
        failedThisTurn.Add(function);
        try
        {
            object? result = call();
            failedThisTurn.Remove(function);
            lastCallFailed = false;
            return result;
        }
        catch (ScriptException error)
        {
            Diagnostic? diagnostic = error.Diagnostics.LastOrDefault(d =>
                d.Kind == DiagnosticKind.Runtime
            ) ?? error.Diagnostics.FirstOrDefault();
            Report(
                diagnostic == null
                    ? new ModProblem(file ?? "?", 0, 0, error.Message, [], true)
                    : ProblemOf(diagnostic, file)
            );
        }
        catch (Exception error)
            when (error is InvalidCastException or ArgumentException or InvalidOperationException)
        {
            Report(new ModProblem(file ?? "?", 0, 0, error.Message, [], true));
        }
        return null;
    }

    private void Report(ModProblem problem)
    {
        problems[problem.File] = [problem];
        if (world == null)
            return;
        if (loggedTurn != world.Turn)
        {
            loggedThisTurn.Clear();
            loggedTurn = world.Turn;
        }
        if (loggedThisTurn.Add(problem.ToString()))
            world.Message(problem.ToString());
    }

    private void Printed(string line)
    {
        if (consoleOutput != null)
            consoleOutput.AppendLine(line);
        else
            world?.Message(line);
    }

    private static ModProblem ProblemOf(Diagnostic diagnostic, string? file) =>
        new(
            diagnostic.File is { } full ? Relative(full) : file ?? "?",
            diagnostic.Line,
            diagnostic.Column,
            diagnostic.Message,
            [
                .. diagnostic.StackTrace.Select(f =>
                    $"in {f.Function} ({(f.File is { } p ? Relative(p) : file)} line {f.Line})"
                ),
            ],
            diagnostic.Kind == DiagnosticKind.Runtime
        );

    private static bool IsEmpty(Registrations r) =>
        r.Monsters.Count == 0 && r.Items.Count == 0 && r.Generator == null && r.Hooks.Count == 0;

    private static bool IsLibrary(string path) =>
        path.StartsWith(LibraryFolder, StringComparison.Ordinal);

    private static string ModuleName(string path) =>
        path.EndsWith(".smolt", StringComparison.Ordinal) ? path[..^".smolt".Length] : path;

    private static string FullPath(string path) =>
        Path.GetFullPath(Path.Combine(HostScripts.Root, path));

    private static string Relative(string full) =>
        HostScripts.IsHostPath(full)
            ? Path.GetRelativePath(HostScripts.Root, full).Replace('\\', '/')
            : full;
}
