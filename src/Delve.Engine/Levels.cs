namespace Delve.Engine;

/// <summary>Floors made in C#, for when no generator mod is registered or it fails.</summary>
public static class FallbackLevel
{
    /// <summary>
    /// Rooms joined by corridors: the player in the first room, stairs in the last (not on the
    /// last floor), and a few of the registered monsters and items.
    /// </summary>
    public static void Build(
        LevelBuilder level,
        IReadOnlyCollection<string> monsters,
        IReadOnlyCollection<string> items
    )
    {
        GameRandom random = level.Random;
        level.Fill(Tile.Wall);
        List<(int X, int Y, int W, int H)> rooms = [];
        for (int tries = 0; tries < 200 && rooms.Count < 7; tries++)
        {
            int w = random.Int(5, 11);
            int h = random.Int(4, 7);
            int x = random.Int(1, level.Width - w - 2);
            int y = random.Int(1, level.Height - h - 2);
            if (
                rooms.Any(r =>
                    x <= r.X + r.W + 1 && r.X <= x + w + 1 && y <= r.Y + r.H + 1 && r.Y <= y + h + 1
                )
            )
                continue;
            rooms.Add((x, y, w, h));
        }

        List<Position> centres = [.. rooms.Select(r => level.Room(r.X, r.Y, r.W, r.H))];
        for (int i = 1; i < centres.Count; i++)
            level.Corridor(centres[i - 1], centres[i]);
        level.PlacePlayer(centres[0]);
        if (level.Number < World.LastLevel)
            level.PlaceStairs(centres[^1]);

        List<string> monsterKinds = [.. monsters];
        List<string> itemKinds = [.. items.Where(i => i != "amulet")];
        for (int i = 1; i < rooms.Count; i++)
        {
            (int x, int y, int w, int h) = rooms[i];
            if (monsterKinds.Count > 0)
                level.Spawn(
                    random.Choose(monsterKinds),
                    new Position(x + random.Int(0, w - 1), y + random.Int(0, h - 1))
                );
            if (itemKinds.Count > 0 && random.Chance(0.5))
                level.PlaceItem(
                    random.Choose(itemKinds),
                    new Position(x + random.Int(0, w - 1), y + random.Int(0, h - 1))
                );
        }
    }

    /// <summary>One open room with stairs in a corner and the player in the middle (for tests).</summary>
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
