using Delve.Engine.Mods;

namespace Delve.Engine;

/// <summary>The player's status line.</summary>
public sealed record Status(
    int Level,
    int Hp,
    int MaxHp,
    int Turn,
    int Seed,
    IReadOnlyList<string> Inventory
);

/// <summary>
/// What the page draws after each turn: the map as rows of glyphs with a colour name per cell
/// ("" where nothing is known, "dim" for what is remembered but not seen), the last messages,
/// the status, how the run ended, and every mod problem.
/// </summary>
public sealed record Frame(
    int Width,
    int Height,
    IReadOnlyList<string> Cells,
    IReadOnlyList<IReadOnlyList<string>> Colours,
    IReadOnlyList<string> Log,
    Status Status,
    bool Over,
    bool Won,
    string? Cause,
    IReadOnlyList<ModProblem> Problems
)
{
    public const int LogLines = 6;

    public static Frame Of(World world, IReadOnlyList<ModProblem> problems)
    {
        GameMap map = world.Map;
        Dictionary<Position, (string Glyph, string Colour)> things = [];
        foreach (Item item in world.Items)
            if (item.Pos is { } at)
                things[at] = (item.Glyph, item.Colour);
        foreach (Monster monster in world.Monsters)
            things[monster.Pos] = (monster.Glyph, monster.Colour);
        things[world.Player.Pos] = (world.Player.Glyph, world.Player.Colour);

        List<string> cells = [];
        List<IReadOnlyList<string>> colours = [];
        for (int y = 0; y < map.Height; y++)
        {
            char[] row = new char[map.Width];
            string[] rowColours = new string[map.Width];
            for (int x = 0; x < map.Width; x++)
            {
                Position pos = new(x, y);
                Tile tile = map.TileAt(pos);
                if (
                    map.IsVisible(pos)
                    && things.TryGetValue(pos, out (string Glyph, string Colour) thing)
                )
                    (row[x], rowColours[x]) = (thing.Glyph[0], thing.Colour);
                else if (map.IsVisible(pos))
                    (row[x], rowColours[x]) = (GlyphOf(tile), ColourOf(tile));
                else if (map.IsRemembered(pos))
                    (row[x], rowColours[x]) = (GlyphOf(tile), "dim");
                else
                    (row[x], rowColours[x]) = (' ', "");
            }
            cells.Add(new string(row));
            colours.Add(rowColours);
        }

        Status status = new(
            world.Level,
            world.Player.Hp,
            world.Player.MaxHp,
            world.Turn,
            world.Seed,
            [.. world.Player.Inventory.Select(i => i.Name)]
        );
        return new Frame(
            map.Width,
            map.Height,
            cells,
            colours,
            [.. world.Log.TakeLast(LogLines)],
            status,
            world.IsOver,
            world.Won,
            world.DeathCause,
            problems
        );
    }

    private static char GlyphOf(Tile tile) =>
        tile switch
        {
            Tile.Floor => '.',
            Tile.Door => '+',
            Tile.StairsDown => '>',
            _ => '#',
        };

    private static string ColourOf(Tile tile) =>
        tile switch
        {
            Tile.Floor => "floor",
            Tile.Door => "door",
            Tile.StairsDown => "stairs",
            _ => "wall",
        };
}
