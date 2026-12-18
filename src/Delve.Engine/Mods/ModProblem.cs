namespace Delve.Engine.Mods;

/// <summary>
/// Something wrong with a mod file: a syntax or scope error (the file isn't live), or an error
/// while it ran (<see cref="IsRuntime"/>), with the script's calls innermost first.
/// </summary>
public sealed record ModProblem(
    string File,
    int Line,
    int Column,
    string Message,
    IReadOnlyList<string> Stack,
    bool IsRuntime
)
{
    public override string ToString() => $"{File} line {Line}: {Message}";
}
