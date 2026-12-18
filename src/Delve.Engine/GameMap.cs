namespace Delve.Engine;

/// <summary>What a map cell is.</summary>
public enum Tile
{
    Wall,
    Floor,
    Door,
    StairsDown,
}

/// <summary>
/// A floor's tiles, and which of them the player sees now or has seen before. Read-only to
/// scripts: only the engine and a generator's <see cref="LevelBuilder"/> change it.
/// </summary>
public sealed class GameMap
{
    private readonly Tile[] tiles;
    private readonly bool[] visible;
    private readonly bool[] remembered;

    internal GameMap(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        Width = width;
        Height = height;
        tiles = new Tile[width * height];
        visible = new bool[width * height];
        remembered = new bool[width * height];
    }

    public int Width { get; }
    public int Height { get; }

    public bool InBounds(Position pos) =>
        pos.X >= 0 && pos.Y >= 0 && pos.X < Width && pos.Y < Height;

    /// <summary>The tile at a position; outside the map is wall.</summary>
    public Tile TileAt(Position pos) => InBounds(pos) ? tiles[Index(pos)] : Tile.Wall;

    internal void SetTile(Position pos, Tile tile)
    {
        if (!InBounds(pos))
            throw new ArgumentOutOfRangeException(nameof(pos), $"{pos} is outside the map.");
        tiles[Index(pos)] = tile;
    }

    /// <summary>Whether an actor may stand there (ignoring other actors).</summary>
    public bool IsWalkable(Position pos) =>
        TileAt(pos) is Tile.Floor or Tile.Door or Tile.StairsDown;

    /// <summary>Whether light passes: walls block sight, everything else doesn't.</summary>
    public bool IsTransparent(Position pos) => TileAt(pos) != Tile.Wall;

    public bool IsVisible(Position pos) => InBounds(pos) && visible[Index(pos)];

    public bool IsRemembered(Position pos) => InBounds(pos) && remembered[Index(pos)];

    internal void ClearVisible() => Array.Clear(visible);

    /// <summary>Marks a position seen now, and so remembered.</summary>
    internal void MarkVisible(Position pos)
    {
        if (!InBounds(pos))
            return;
        visible[Index(pos)] = true;
        remembered[Index(pos)] = true;
    }

    private int Index(Position pos) => pos.Y * Width + pos.X;
}
