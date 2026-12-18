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
    private World? world;

    public ModRuntime(IReadOnlyDictionary<string, string> files)
    {
        smolt = new SmoltLang(new LineWriter(Printed), TextWriter.Null);
        GameHost.Configure(smolt, registrar);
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
            registrar.Begin("(console)");
            smolt.Run(entry);
            Registrations made = registrar.End();
            if (!smolt.HasError && !smolt.HasRuntimeError && !IsEmpty(made))
                Content.Replace("(console) " + Guid.NewGuid(), made);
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
            Call(Content.FileOfMonster(monster.Kind), act, monster, World);
    }

    public void Raise(string evt, params object?[] args)
    {
        foreach ((string file, ScriptValue handler) in Content.HooksWithFiles(evt).ToArray())
            Call(file, handler, args);
    }

    public bool Use(Item item, Actor user)
    {
        if (Content.Item(item.Kind)?.OnUse is not { } onUse)
        {
            World.Message($"You can't use the {item.Name}.");
            return false;
        }
        return Call(Content.FileOfItem(item.Kind), onUse, item, user, World) is true;
    }

    public void PickedUp(Item item, Actor user)
    {
        if (Content.Item(item.Kind)?.OnPickUp is { } onPickUp)
            Call(Content.FileOfItem(item.Kind), onPickUp, item, user, World);
    }

    public void Generate(World world, int level)
    {
        (GameMap map, Position player) = FallbackLevel.OpenRoom();
        world.BeginLevel(map, player);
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
        problems.Remove(path);
        return true;
    }

    // Calls a mod's function for the game; an error is reported on the file, and gives nil.
    private object? Call(string? file, ScriptValue function, params object?[] arguments)
    {
        try
        {
            return smolt.Call(function, arguments);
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
