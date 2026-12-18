using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Delve.Web;

/// <summary>
/// What web/game-worker.js calls. Each worker runs its own .NET runtime on its only thread; the
/// game worker uses these, the help worker <see cref="HelpExports"/>.
/// </summary>
[SupportedOSPlatform("browser")]
public static partial class GameExports
{
    private static readonly GameService game = new();

    [JSExport]
    public static string Start(int seed, string filesJson) => game.Start(seed, filesJson);

    [JSExport]
    public static string NewGame(int seed) => game.NewGame(seed);

    [JSExport]
    public static string Command(string name) => game.Command(name);

    [JSExport]
    public static string Update(string path, string source) => game.Update(path, source);

    [JSExport]
    public static string Console(string entry) => game.Console(entry);
}

/// <summary>What web/help-worker.js calls, for the editor.</summary>
[SupportedOSPlatform("browser")]
public static partial class HelpExports
{
    private static readonly HelpService help = new();

    [JSExport]
    public static void SetFiles(string filesJson) => help.SetFiles(filesJson);

    [JSExport]
    public static void SetFile(string path, string source) => help.SetFile(path, source);

    [JSExport]
    public static string Check(string path, string source) => help.Check(path, source);

    [JSExport]
    public static string Complete(string path, string source, int line, int column) =>
        help.Complete(path, source, line, column);

    [JSExport]
    public static string Hover(string path, string source, int line, int column) =>
        help.Hover(path, source, line, column);

    [JSExport]
    public static string Signature(string path, string source, int line, int column) =>
        help.Signature(path, source, line, column);

    [JSExport]
    public static string Format(string source) => help.Format(source);

    /// <summary>The built-in mod files by path, as JSON, for the page to start from.</summary>
    [JSExport]
    public static string BuiltInFiles() =>
        WebJson.Write(
            new Dictionary<string, string>(Delve.Engine.Mods.BuiltInMods.Load()),
            WebJson.Default.DictionaryStringString
        );
}
