using Delve.Engine;

namespace Delve.Tests;

public class FrameTests
{
    private static World Corridor()
    {
        (World world, _) = FakeHooks.NewWorld();
        GameMap map = new(30, 3);
        for (int x = 1; x < 29; x++)
            map.SetTile(new Position(x, 1), Tile.Floor);
        world.BeginLevel(map, new Position(1, 1));
        return world;
    }

    [Fact]
    public void Frame_shows_what_is_visible()
    {
        World world = Corridor();
        world.SpawnAt("goblin", new Position(4, 1));
        world.PlaceItem("potion", new Position(3, 1));

        Frame frame = Frame.Of(world, []);

        Assert.Equal((30, 3), (frame.Width, frame.Height));
        Assert.StartsWith("#@.!g....", frame.Cells[1]);
        Assert.Equal("white", frame.Colours[1][1]);
        Assert.Equal("green", frame.Colours[1][4]);
        Assert.Equal("floor", frame.Colours[1][2]);
        Assert.Equal("wall", frame.Colours[1][0]);
    }

    [Fact]
    public void Frame_hides_unseen_cells()
    {
        World world = Corridor();

        Frame frame = Frame.Of(world, []);

        Assert.Equal(' ', frame.Cells[1][20]);
        Assert.Equal("", frame.Colours[1][20]);
    }

    [Fact]
    public void Frame_dims_remembered_cells_and_hides_monsters_there()
    {
        World world = Corridor();
        world.SpawnAt("goblin", new Position(5, 1));
        Assert.True(world.Teleport(world.Player, new Position(25, 1)));
        world.PlayerTurn(new WaitCommand());

        Frame frame = Frame.Of(world, []);

        Assert.Equal('.', frame.Cells[1][5]);
        Assert.Equal("dim", frame.Colours[1][5]);
    }

    [Fact]
    public void Frame_carries_status_log_and_outcome()
    {
        World world = Corridor();
        world.Message("hello");

        Frame frame = Frame.Of(world, []);

        Assert.Equal(1, frame.Status.Level);
        Assert.Equal(20, frame.Status.Hp);
        Assert.Equal(1, frame.Status.Seed);
        Assert.Equal("hello", frame.Log[^1]);
        Assert.False(frame.Over);
    }

    [Fact]
    public void Frame_log_keeps_the_last_six()
    {
        World world = Corridor();
        for (int i = 0; i < 10; i++)
            world.Message("line " + i);

        Assert.Equal(
            ["line 4", "line 5", "line 6", "line 7", "line 8", "line 9"],
            Frame.Of(world, []).Log
        );
    }
}
