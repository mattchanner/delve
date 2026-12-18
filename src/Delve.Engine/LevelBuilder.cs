namespace Delve.Engine;

/// <summary>
/// What a generator mod builds a floor with: <c>generate(level)</c> gets one. The map starts all
/// wall; carve rooms and corridors, then place the player, the stairs, monsters and items.
/// </summary>
public sealed class LevelBuilder
{
    public const int DefaultWidth = 60;
    public const int DefaultHeight = 30;

    internal readonly List<(string Kind, Position At)> spawns = [];
    internal readonly List<(string Kind, Position At)> placedItems = [];

    internal LevelBuilder(int number, GameRandom random)
    {
        Number = number;
        Random = random;
        Map = new GameMap(DefaultWidth, DefaultHeight);
    }

    internal GameMap Map { get; }

    /// <summary>Which floor this is, from 1 to 5.</summary>
    public int Number { get; }

    public int Width => Map.Width;
    public int Height => Map.Height;

    /// <summary>The run's random numbers.</summary>
    public GameRandom Random { get; }

    /// <summary>Where the player starts, once placed.</summary>
    public Position? Player { get; private set; }

    public Tile TileAt(Position pos) => Map.TileAt(pos);

    /// <summary>Sets one tile; outside the map is ignored.</summary>
    public void SetTile(int x, int y, Tile tile)
    {
        if (Map.InBounds(new Position(x, y)))
            Map.SetTile(new Position(x, y), tile);
    }

    /// <summary>Sets every tile.</summary>
    public void Fill(Tile tile)
    {
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
            Map.SetTile(new Position(x, y), tile);
    }

    /// <summary>Carves floor over x to x + width - 1 and y to y + height - 1; returns its middle.</summary>
    public Position Room(int x, int y, int width, int height)
    {
        for (int row = y; row < y + height; row++)
        for (int column = x; column < x + width; column++)
            SetTile(column, row, Tile.Floor);
        return new Position(x + width / 2, y + height / 2);
    }

    /// <summary>Carves an L-shaped corridor: along x first, then along y.</summary>
    public void Corridor(Position from, Position to)
    {
        for (int x = Math.Min(from.X, to.X); x <= Math.Max(from.X, to.X); x++)
            Carve(x, from.Y);
        for (int y = Math.Min(from.Y, to.Y); y <= Math.Max(from.Y, to.Y); y++)
            Carve(to.X, y);
    }

    public void PlacePlayer(Position pos) => Player = pos;

    public void PlaceStairs(Position pos) => SetTile(pos.X, pos.Y, Tile.StairsDown);

    /// <summary>A monster to make once the floor is built (refused then if the tile isn't free).</summary>
    public void Spawn(string kind, Position pos) => spawns.Add((kind, pos));

    public void PlaceItem(string kind, Position pos) => placedItems.Add((kind, pos));

    private void Carve(int x, int y)
    {
        if (Map.TileAt(new Position(x, y)) == Tile.Wall)
            SetTile(x, y, Tile.Floor);
    }
}
