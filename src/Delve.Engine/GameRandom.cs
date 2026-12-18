using Smolt.Modules;

namespace Delve.Engine;

/// <summary>
/// The run's random numbers, from its seed, so a run can be played again. Mods use it as
/// <c>world.random</c>: <c>int(min, max)</c>, <c>chance(p)</c>, <c>pick(list)</c>.
/// </summary>
public sealed class GameRandom(int seed)
{
    private readonly Random random = new(seed);

    /// <summary>A whole number from <paramref name="min"/> to <paramref name="max"/>, both included.</summary>
    [Doc("A whole number from min to max, both included.")]
    public int Int(int min, int max) => max < min ? min : random.Next(min, max + 1);

    /// <summary>True with probability <paramref name="p"/> (0 to 1).</summary>
    [Doc("True with probability p (0 to 1).")]
    public bool Chance(double p) => random.NextDouble() < p;

    /// <summary>One item of a script's list, or nil when it is empty.</summary>
    [Doc("One item of a list at random, or nil when it is empty.")]
    public object? Pick(IList<object?> items) =>
        items.Count == 0 ? null : items[random.Next(items.Count)];

    /// <summary>One item of a list, for the engine.</summary>
    public T Choose<T>(IReadOnlyList<T> items) => items[random.Next(items.Count)];
}
