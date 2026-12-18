namespace Delve.Engine;

/// <summary>Floors made in C#, for when no generator mod is registered or it fails.</summary>
public static class FallbackLevel
{
    /// <summary>One open room with stairs in a corner and the player in the middle.</summary>
    public static (GameMap Map, Position Player) OpenRoom(int width = 40, int height = 20)
    {
        GameMap map = new(width, height);
        for (int y = 1; y < height - 1; y++)
        for (int x = 1; x < width - 1; x++)
            map.SetTile(new Position(x, y), Tile.Floor);
        map.SetTile(new Position(width - 2, height - 2), Tile.StairsDown);
        return (map, new Position(width / 2, height / 2));
    }
}
