using Delve.Engine;

namespace Delve.Tests;

public class WorldTests
{
    private static readonly Position Start = new(10, 10);

    [Fact]
    public void Start_generates_level_one_and_sees_around_the_player()
    {
        (World world, FakeHooks hooks) = FakeHooks.NewWorld();

        Assert.Equal(1, world.Level);
        Assert.Equal(Start, world.Player.Pos);
        Assert.Contains("generate 1", hooks.Calls);
        Assert.Contains("raise enterLevel", hooks.Calls);
        Assert.True(world.Map.IsVisible(new Position(12, 12)));
    }

    [Fact]
    public void Moving_into_wall_takes_no_turn()
    {
        (World world, _) = FakeHooks.NewWorld();
        world.BeginLevel(FieldOfViewTests.OpenRoom(3, 3), new Position(1, 1));

        Assert.False(world.PlayerTurn(new MoveCommand(Direction.North)));
        Assert.Equal(0, world.Turn);
    }

    [Fact]
    public void Moving_takes_a_turn()
    {
        (World world, _) = FakeHooks.NewWorld();

        Assert.True(world.PlayerTurn(new MoveCommand(Direction.East)));
        Assert.Equal(new Position(11, 10), world.Player.Pos);
        Assert.Equal(1, world.Turn);
    }

    [Fact]
    public void Move_onto_actor_or_off_map_returns_false()
    {
        (World world, _) = FakeHooks.NewWorld();
        Monster goblin = world.SpawnAt("goblin", new Position(11, 10))!;
        Monster other = world.SpawnAt("goblin", new Position(1, 1))!;

        Assert.False(world.Move(goblin, Direction.West));
        Assert.False(world.Move(other, Direction.North));
        Assert.Equal(new Position(1, 1), other.Pos);
        Assert.Equal(new Position(11, 10), goblin.Pos);
    }

    [Fact]
    public void Move_through_passes_walls()
    {
        (World world, _) = FakeHooks.NewWorld();
        Monster ghost = world.SpawnAt("goblin", new Position(1, 1))!;

        Assert.True(world.MoveThrough(ghost, Direction.West));
        Assert.Equal(new Position(0, 1), ghost.Pos);
        Assert.False(world.MoveThrough(ghost, Direction.West));
        Assert.Equal(new Position(0, 1), ghost.Pos);
    }

    [Fact]
    public void Move_towards_goes_round_a_blocked_step()
    {
        (World world, _) = FakeHooks.NewWorld();
        Monster goblin = world.SpawnAt("goblin", new Position(5, 5))!;
        world.SpawnAt("goblin", new Position(6, 6));

        Assert.True(world.MoveTowards(goblin, new Position(9, 9)));
        Assert.Equal(4, goblin.Pos.DistanceTo(new Position(9, 9)));
    }

    [Fact]
    public void Move_away_increases_distance()
    {
        (World world, _) = FakeHooks.NewWorld();
        Monster goblin = world.SpawnAt("goblin", new Position(12, 10))!;

        Assert.True(world.MoveAway(goblin, world.Player.Pos));
        Assert.Equal(3, goblin.Pos.DistanceTo(world.Player.Pos));
    }

    [Fact]
    public void Bump_attacks_monster()
    {
        (World world, _) = FakeHooks.NewWorld();
        Monster goblin = world.SpawnAt("goblin", new Position(11, 10))!;

        Assert.True(world.PlayerTurn(new MoveCommand(Direction.East)));

        Assert.Equal(Start, world.Player.Pos);
        Assert.True(goblin.Hp < 7);
        Assert.Contains(world.Log, line => line.StartsWith("You hit the goblin"));
    }

    [Fact]
    public void Attack_with_damage_deals_that_much()
    {
        (World world, _) = FakeHooks.NewWorld();
        Monster goblin = world.SpawnAt("goblin", new Position(11, 10))!;

        Assert.Equal(4, world.Attack(goblin, world.Player, 4));
        Assert.Equal(16, world.Player.Hp);
        Assert.Contains("The goblin hits you (4).", world.Log);
    }

    [Fact]
    public void Monster_acts_speed_times()
    {
        (World world, FakeHooks hooks) = FakeHooks.NewWorld();
        world.SpawnAt("bat", new Position(2, 2));
        world.SpawnAt("goblin", new Position(3, 3));

        world.PlayerTurn(new WaitCommand());

        Assert.Equal(2, hooks.Calls.Count(c => c == "act bat"));
        Assert.Equal(1, hooks.Calls.Count(c => c == "act goblin"));
    }

    [Fact]
    public void Dead_monster_removed_and_kill_raised()
    {
        (World world, FakeHooks hooks) = FakeHooks.NewWorld();
        Monster goblin = world.SpawnAt("goblin", new Position(11, 10))!;

        world.Attack(world.Player, goblin, 50);
        world.PlayerTurn(new WaitCommand());

        Assert.DoesNotContain(goblin, world.Monsters);
        Assert.Contains("raise kill", hooks.Calls);
        Assert.Contains("The goblin dies.", world.Log);
    }

    [Fact]
    public void Dead_monster_does_not_act()
    {
        (World world, FakeHooks hooks) = FakeHooks.NewWorld();
        Monster goblin = world.SpawnAt("goblin", new Position(5, 5))!;
        goblin.Hp = 0;

        world.PlayerTurn(new WaitCommand());

        Assert.DoesNotContain("act goblin", hooks.Calls);
    }

    [Fact]
    public void Player_death_ends_game_with_cause()
    {
        (World world, FakeHooks hooks) = FakeHooks.NewWorld();
        world.SpawnAt("goblin", new Position(11, 10));
        hooks.OnAct = (m, w) => w.Attack(m, w.Player, 50);

        world.PlayerTurn(new WaitCommand());

        Assert.True(world.IsOver);
        Assert.False(world.Won);
        Assert.Equal("Killed by a goblin.", world.DeathCause);
        Assert.False(world.PlayerTurn(new WaitCommand()));
    }

    [Fact]
    public void Hp_setter_clamps()
    {
        (World world, _) = FakeHooks.NewWorld();

        world.Player.Hp = 99;
        Assert.Equal(20, world.Player.Hp);
        world.Player.Hp = -5;
        Assert.Equal(0, world.Player.Hp);
    }

    [Fact]
    public void Hp_set_to_zero_kills_the_player_at_the_end_of_the_turn()
    {
        (World world, _) = FakeHooks.NewWorld();

        world.Player.Hp = 0;
        world.PlayerTurn(new WaitCommand());

        Assert.True(world.IsOver);
        Assert.Equal("Died.", world.DeathCause);
    }

    [Fact]
    public void Monster_stats_follow_kind_change()
    {
        Content content = new();
        (World world, _) = FakeHooks.NewWorld(content);
        Monster goblin = world.SpawnAt("goblin", new Position(5, 5))!;

        content.Replace(
            "test.smolt",
            Registrations.Empty with
            {
                Monsters = new Dictionary<string, MonsterKind>
                {
                    ["goblin"] = new("goblin", "G", "red", 3, 5, 1, null),
                },
            }
        );

        Assert.Equal(3, goblin.MaxHp);
        Assert.Equal(3, goblin.Hp);
        Assert.Equal(5, goblin.Attack);
        Assert.Equal("G", goblin.Glyph);
    }

    [Fact]
    public void Unknown_kind_monster_is_skipped()
    {
        Content content = new();
        (World world, FakeHooks hooks) = FakeHooks.NewWorld(content);
        Monster goblin = world.SpawnAt("goblin", new Position(5, 5))!;

        content.Replace("test.smolt", Registrations.Empty);
        world.PlayerTurn(new WaitCommand());

        Assert.DoesNotContain("act goblin", hooks.Calls);
        Assert.Contains(goblin, world.Monsters);
        Assert.Equal(7, goblin.MaxHp);
    }

    [Fact]
    public void Spawn_unknown_kind_or_on_a_wall_gives_nil()
    {
        (World world, _) = FakeHooks.NewWorld();

        Assert.Null(world.SpawnAt("dragon", new Position(5, 5)));
        Assert.Null(world.SpawnAt("goblin", new Position(0, 0)));
        Assert.Null(world.SpawnAt("goblin", Start));
    }

    [Fact]
    public void Spawn_near_finds_a_free_place_next_to_the_actor()
    {
        (World world, _) = FakeHooks.NewWorld();

        Monster goblin = world.SpawnNear("goblin", world.Player)!;

        Assert.Equal(1, goblin.Pos.DistanceTo(Start));
    }

    [Fact]
    public void Monsters_near_by_distance()
    {
        (World world, _) = FakeHooks.NewWorld();
        Monster far = world.SpawnAt("goblin", new Position(14, 10))!;
        Monster near = world.SpawnAt("goblin", new Position(11, 11))!;
        world.SpawnAt("goblin", new Position(1, 1));

        Assert.Equal([near, far], world.MonstersNear(Start, 4));
    }

    [Fact]
    public void Can_see_is_blocked_by_walls()
    {
        (World world, _) = FakeHooks.NewWorld();
        Monster goblin = world.SpawnAt("goblin", new Position(5, 10))!;
        Assert.True(world.CanSee(goblin, Start));

        world.Map.SetTile(new Position(7, 10), Tile.Wall);

        Assert.False(world.CanSee(goblin, Start));
    }

    [Fact]
    public void Picking_up_takes_the_item_and_calls_hooks()
    {
        (World world, FakeHooks hooks) = FakeHooks.NewWorld();
        Item potion = world.PlaceItem("potion", Start)!;

        Assert.True(world.PlayerTurn(new PickUpCommand()));

        Assert.Equal([potion], world.Player.Inventory);
        Assert.Null(potion.Pos);
        Assert.Contains("pickedUp potion", hooks.Calls);
        Assert.Contains("raise pickUp", hooks.Calls);
    }

    [Fact]
    public void Picking_up_nothing_takes_no_turn()
    {
        (World world, _) = FakeHooks.NewWorld();

        Assert.False(world.PlayerTurn(new PickUpCommand()));
    }

    [Fact]
    public void Use_consumes_when_hook_says_so()
    {
        (World world, FakeHooks hooks) = FakeHooks.NewWorld();
        world.PlaceItem("potion", Start);
        world.PlayerTurn(new PickUpCommand());

        hooks.OnUse = (_, _) => false;
        Assert.True(world.PlayerTurn(new UseCommand(1)));
        Assert.Single(world.Player.Inventory);

        hooks.OnUse = (_, _) => true;
        Assert.True(world.PlayerTurn(new UseCommand(1)));
        Assert.Empty(world.Player.Inventory);
        Assert.False(world.PlayerTurn(new UseCommand(1)));
    }

    [Fact]
    public void Picking_up_amulet_wins()
    {
        (World world, _) = FakeHooks.NewWorld();
        world.PlaceItem("amulet", Start);

        world.PlayerTurn(new PickUpCommand());

        Assert.True(world.IsOver);
        Assert.True(world.Won);
    }

    [Fact]
    public void Descend_needs_stairs_and_generates_the_next_level()
    {
        (World world, FakeHooks hooks) = FakeHooks.NewWorld();
        Assert.False(world.PlayerTurn(new DescendCommand()));

        world.BeginLevel(world.Map, new Position(18, 18));
        Assert.True(world.PlayerTurn(new DescendCommand()));

        Assert.Equal(2, world.Level);
        Assert.Contains("generate 2", hooks.Calls);
    }

    [Fact]
    public void Fov_updated_after_turn()
    {
        (World world, _) = FakeHooks.NewWorld();
        world.Map.SetTile(new Position(12, 10), Tile.Wall);
        world.Map.SetTile(new Position(12, 9), Tile.Wall);
        world.Map.SetTile(new Position(12, 11), Tile.Wall);
        world.BeginLevel(world.Map, Start);
        Assert.False(world.Map.IsVisible(new Position(14, 10)));

        Assert.True(world.Teleport(world.Player, new Position(14, 12)));
        world.PlayerTurn(new WaitCommand());

        Assert.True(world.Map.IsVisible(new Position(14, 10)));
    }

    [Fact]
    public void Same_seed_same_damage()
    {
        int Hit(int seed)
        {
            (World world, _) = FakeHooks.NewWorld(seed: seed);
            Monster goblin = world.SpawnAt("goblin", new Position(11, 10))!;
            return world.Attack(world.Player, goblin);
        }

        Assert.Equal(Hit(5), Hit(5));
    }
}
