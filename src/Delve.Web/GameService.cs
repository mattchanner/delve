using Delve.Engine;
using Delve.Engine.Mods;

namespace Delve.Web;

/// <summary>
/// The game as the page's game worker drives it, answered as JSON: start a run, take a command,
/// take an edited file, run a console entry. Each answer carries the frame to draw.
/// </summary>
public sealed class GameService
{
    private ModRuntime? runtime;

    /// <summary>Loads the mod files (path to source, as JSON) and starts a run from a seed.</summary>
    public string Start(int seed, string filesJson)
    {
        runtime = new ModRuntime(WebJson.Files(filesJson));
        runtime.NewGame(seed);
        return FrameJson();
    }

    /// <summary>A new run with the mods as they are now.</summary>
    public string NewGame(int seed)
    {
        if (runtime == null)
            return NotStarted();
        runtime.NewGame(seed);
        return FrameJson();
    }

    /// <summary>
    /// One of: n, ne, e, se, s, sw, w, nw (move or attack), wait, pickup, use1 to use9, descend.
    /// Anything else, or a move into a wall, takes no turn.
    /// </summary>
    public string Command(string name)
    {
        if (runtime == null)
            return NotStarted();
        if (CommandOf(name) is { } command)
            runtime.World.PlayerTurn(command);
        return FrameJson();
    }

    public string Update(string path, string source)
    {
        if (runtime == null)
            return NotStarted();
        IReadOnlyList<ModProblem> problems = runtime.Update(path, source);
        return WebJson.Write(new UpdateResult(problems, Current()), WebJson.Default.UpdateResult);
    }

    public string Console(string entry)
    {
        if (runtime == null)
            return NotStarted();
        string output = runtime.Evaluate(entry);
        return WebJson.Write(new ConsoleResult(output, Current()), WebJson.Default.ConsoleResult);
    }

    internal static PlayerCommand? CommandOf(string name) =>
        name switch
        {
            "n" => new MoveCommand(Direction.North),
            "ne" => new MoveCommand(Direction.NorthEast),
            "e" => new MoveCommand(Direction.East),
            "se" => new MoveCommand(Direction.SouthEast),
            "s" => new MoveCommand(Direction.South),
            "sw" => new MoveCommand(Direction.SouthWest),
            "w" => new MoveCommand(Direction.West),
            "nw" => new MoveCommand(Direction.NorthWest),
            "wait" => new WaitCommand(),
            "pickup" => new PickUpCommand(),
            "descend" => new DescendCommand(),
            _ when name.StartsWith("use", StringComparison.Ordinal)
                    && int.TryParse(name[3..], out int slot) => new UseCommand(slot),
            _ => null,
        };

    private Frame Current() => Frame.Of(runtime!.World, runtime.Problems);

    private string FrameJson() => WebJson.Write(Current(), WebJson.Default.Frame);

    private static string NotStarted() =>
        WebJson.Write(new ErrorResult("The game hasn't started."), WebJson.Default.ErrorResult);
}
