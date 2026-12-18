using Smolt.Modules;

namespace Delve.Engine;

/// <summary>One of the eight ways to step on the grid.</summary>
public enum Direction
{
    North,
    NorthEast,
    East,
    SouthEast,
    South,
    SouthWest,
    West,
    NorthWest,
}

/// <summary>What each <see cref="Direction"/> adds to a position; y grows downwards.</summary>
public static class Directions
{
    public static (int Dx, int Dy) Offset(Direction direction) =>
        direction switch
        {
            Direction.North => (0, -1),
            Direction.NorthEast => (1, -1),
            Direction.East => (1, 0),
            Direction.SouthEast => (1, 1),
            Direction.South => (0, 1),
            Direction.SouthWest => (-1, 1),
            Direction.West => (-1, 0),
            Direction.NorthWest => (-1, -1),
            _ => throw new ArgumentOutOfRangeException(nameof(direction)),
        };

    /// <summary>The direction of a step of at most one in each axis, or null for no step.</summary>
    public static Direction? Of(int dx, int dy) =>
        (Math.Sign(dx), Math.Sign(dy)) switch
        {
            (0, -1) => Direction.North,
            (1, -1) => Direction.NorthEast,
            (1, 0) => Direction.East,
            (1, 1) => Direction.SouthEast,
            (0, 1) => Direction.South,
            (-1, 1) => Direction.SouthWest,
            (-1, 0) => Direction.West,
            (-1, -1) => Direction.NorthWest,
            _ => null,
        };
}

/// <summary>A place on the map: x to the right, y downwards, from 0.</summary>
public readonly record struct Position(int X, int Y)
{
    /// <summary>The position one step away.</summary>
    [Doc("The position one step away in a direction.")]
    public Position Step(Direction direction)
    {
        (int dx, int dy) = Directions.Offset(direction);
        return new Position(X + dx, Y + dy);
    }

    /// <summary>Steps needed to get there, diagonals counting one (Chebyshev distance).</summary>
    [Doc("Steps needed to get there, diagonals counting one.")]
    public int DistanceTo(Position other) => Math.Max(Math.Abs(other.X - X), Math.Abs(other.Y - Y));

    /// <summary>The step that goes most directly towards another position (North when it's here).</summary>
    [Doc("The step that goes most directly towards another position.")]
    public Direction DirectionTo(Position other) =>
        Directions.Of(other.X - X, other.Y - Y) ?? Direction.North;

    public override string ToString() => $"({X}, {Y})";
}
