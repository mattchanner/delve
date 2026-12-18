namespace Delve.Engine;

/// <summary>What can be seen from a position: recursive shadowcasting over the eight octants.</summary>
public static class FieldOfView
{
    // For each octant, how its rows and columns map onto x and y.
    private static readonly (int Xx, int Xy, int Yx, int Yy)[] Octants =
    [
        (1, 0, 0, 1),
        (0, 1, 1, 0),
        (0, -1, 1, 0),
        (-1, 0, 0, 1),
        (-1, 0, 0, -1),
        (0, -1, -1, 0),
        (0, 1, -1, 0),
        (1, 0, 0, -1),
    ];

    /// <summary>
    /// Clears what was visible and marks what is seen from <paramref name="origin"/> within
    /// <paramref name="radius"/>. Walls are seen but hide what is behind them.
    /// </summary>
    public static void Compute(GameMap map, Position origin, int radius)
    {
        map.ClearVisible();
        map.MarkVisible(origin);
        foreach ((int xx, int xy, int yx, int yy) in Octants)
            Cast(map, origin, radius, 1, 1.0, 0.0, xx, xy, yx, yy);
    }

    private static void Cast(
        GameMap map,
        Position origin,
        int radius,
        int row,
        double start,
        double end,
        int xx,
        int xy,
        int yx,
        int yy
    )
    {
        if (start < end)
            return;
        int limit = radius * radius + radius;
        for (int distance = row; distance <= radius; distance++)
        {
            bool blocked = false;
            double newStart = start;
            for (int dx = -distance, dy = -distance; dx <= 0; dx++)
            {
                double leftSlope = (dx - 0.5) / (dy + 0.5);
                double rightSlope = (dx + 0.5) / (dy - 0.5);
                if (start < rightSlope)
                    continue;
                if (end > leftSlope)
                    break;

                Position pos = new(origin.X + dx * xx + dy * xy, origin.Y + dx * yx + dy * yy);
                if (dx * dx + dy * dy <= limit)
                    map.MarkVisible(pos);

                bool opaque = !map.IsTransparent(pos);
                if (blocked)
                {
                    if (opaque)
                    {
                        newStart = rightSlope;
                        continue;
                    }
                    blocked = false;
                    start = newStart;
                }
                else if (opaque && distance < radius)
                {
                    blocked = true;
                    Cast(map, origin, radius, distance + 1, start, leftSlope, xx, xy, yx, yy);
                    newStart = rightSlope;
                }
            }
            if (blocked)
                break;
        }
    }
}
