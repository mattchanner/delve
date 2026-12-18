using Delve.Engine;

namespace Delve.Tests;

public class MapTests
{
    [Fact]
    public void Step_moves_by_the_offset() =>
        Assert.Equal(new Position(6, 4), new Position(5, 5).Step(Direction.NorthEast));

    [Fact]
    public void Distance_is_chebyshev() =>
        Assert.Equal(5, new Position(0, 0).DistanceTo(new Position(3, 5)));

    [Fact]
    public void Direction_to_points_the_way()
    {
        Assert.Equal(Direction.SouthWest, new Position(5, 5).DirectionTo(new Position(2, 9)));
        Assert.Equal(Direction.East, new Position(5, 5).DirectionTo(new Position(9, 5)));
    }

    [Fact]
    public void Out_of_bounds_is_wall_and_not_walkable()
    {
        GameMap map = new(10, 10);
        map.SetTile(new Position(0, 0), Tile.Floor);

        Assert.Equal(Tile.Wall, map.TileAt(new Position(-1, 0)));
        Assert.Equal(Tile.Wall, map.TileAt(new Position(10, 3)));
        Assert.False(map.IsWalkable(new Position(-1, 0)));
        Assert.True(map.IsWalkable(new Position(0, 0)));
    }

    [Fact]
    public void Doors_and_stairs_are_walkable()
    {
        GameMap map = new(3, 1);
        map.SetTile(new Position(0, 0), Tile.Door);
        map.SetTile(new Position(1, 0), Tile.StairsDown);

        Assert.True(map.IsWalkable(new Position(0, 0)));
        Assert.True(map.IsWalkable(new Position(1, 0)));
        Assert.False(map.IsWalkable(new Position(2, 0)));
    }

    [Fact]
    public void Same_seed_same_numbers()
    {
        GameRandom a = new(42);
        GameRandom b = new(42);

        Assert.Equal(
            Enumerable.Range(0, 10).Select(_ => a.Int(1, 100)),
            Enumerable.Range(0, 10).Select(_ => b.Int(1, 100))
        );
    }

    [Fact]
    public void Int_is_inclusive()
    {
        GameRandom random = new(1);
        HashSet<int> seen = [.. Enumerable.Range(0, 200).Select(_ => random.Int(1, 3))];

        Assert.Equal([1, 2, 3], seen.Order());
    }
}
