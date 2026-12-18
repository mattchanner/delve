using Delve.Engine;

namespace Delve.Tests;

public class FieldOfViewTests
{
    internal static GameMap OpenRoom(int width = 11, int height = 11)
    {
        GameMap map = new(width, height);
        for (int y = 1; y < height - 1; y++)
        for (int x = 1; x < width - 1; x++)
            map.SetTile(new Position(x, y), Tile.Floor);
        return map;
    }

    [Fact]
    public void Fov_sees_open_room_within_radius()
    {
        GameMap map = OpenRoom();

        FieldOfView.Compute(map, new Position(5, 5), 8);

        Assert.True(map.IsVisible(new Position(1, 1)));
        Assert.True(map.IsVisible(new Position(9, 9)));
        Assert.True(map.IsVisible(new Position(0, 5)));
    }

    [Fact]
    public void Fov_stops_at_the_radius()
    {
        GameMap map = OpenRoom(30, 3);

        FieldOfView.Compute(map, new Position(1, 1), 8);

        Assert.True(map.IsVisible(new Position(9, 1)));
        Assert.False(map.IsVisible(new Position(10, 1)));
    }

    [Fact]
    public void Fov_wall_blocks_tiles_behind_it()
    {
        GameMap map = OpenRoom();
        map.SetTile(new Position(5, 3), Tile.Wall);

        FieldOfView.Compute(map, new Position(5, 5), 8);

        Assert.True(map.IsVisible(new Position(5, 3)));
        Assert.False(map.IsVisible(new Position(5, 2)));
    }

    [Fact]
    public void Fov_remembers_after_clear()
    {
        GameMap map = OpenRoom();
        FieldOfView.Compute(map, new Position(5, 5), 8);

        map.ClearVisible();

        Assert.False(map.IsVisible(new Position(1, 1)));
        Assert.True(map.IsRemembered(new Position(1, 1)));
    }

    [Fact]
    public void Compute_clears_what_was_visible_before()
    {
        GameMap map = OpenRoom(30, 3);
        FieldOfView.Compute(map, new Position(1, 1), 3);

        FieldOfView.Compute(map, new Position(20, 1), 3);

        Assert.False(map.IsVisible(new Position(1, 1)));
        Assert.True(map.IsRemembered(new Position(1, 1)));
    }
}
