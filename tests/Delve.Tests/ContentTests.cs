using Delve.Engine;
using Smolt;
using Smolt.Runtime;

namespace Delve.Tests;

public class ContentTests
{
    private static MonsterKind Goblin(int hp = 7) => new("goblin", "g", "green", hp, 2, 1, null);

    private static Registrations With(params MonsterKind[] monsters) =>
        Registrations.Empty with
        {
            Monsters = monsters.ToDictionary(m => m.Id),
        };

    internal static ScriptValue Function(string source)
    {
        SmoltLang smolt = new(TextWriter.Null, TextWriter.Null);
        smolt.Run("let f = " + source);
        return smolt.GetGlobal<ScriptValue>("f");
    }

    [Fact]
    public void Replace_drops_what_the_file_registered_before()
    {
        Content content = new();
        content.Replace("a.smolt", With(Goblin(), new MonsterKind("rat", "r", "", 3, 1, 1, null)));

        content.Replace("a.smolt", With(Goblin(9)));

        Assert.Equal(9, content.Monster("goblin")!.MaxHp);
        Assert.Null(content.Monster("rat"));
    }

    [Fact]
    public void Two_files_same_id_later_wins_and_earlier_returns()
    {
        Content content = new();
        content.Replace("a.smolt", With(Goblin(7)));
        content.Replace("b.smolt", With(Goblin(12)));

        Assert.Equal(12, content.Monster("goblin")!.MaxHp);

        content.Replace("b.smolt", Registrations.Empty);

        Assert.Equal(7, content.Monster("goblin")!.MaxHp);
    }

    [Fact]
    public void Editing_an_earlier_file_keeps_its_load_order()
    {
        Content content = new();
        content.Replace("a.smolt", With(Goblin(7)));
        content.Replace("b.smolt", With(Goblin(12)));

        content.Replace("a.smolt", With(Goblin(8)));

        Assert.Equal(12, content.Monster("goblin")!.MaxHp);
    }

    [Fact]
    public void Hooks_for_event_in_file_order()
    {
        Content content = new();
        ScriptValue first = Function("() => 1");
        ScriptValue second = Function("() => 2");
        ScriptValue other = Function("() => 3");
        content.Replace("a.smolt", Registrations.Empty with { Hooks = [("kill", first)] });
        content.Replace(
            "b.smolt",
            Registrations.Empty with
            {
                Hooks = [("kill", second), ("turn", other)],
            }
        );

        Assert.Equal([first, second], content.HooksFor("kill"));
        Assert.Equal([other], content.HooksFor("turn"));
    }

    [Fact]
    public void Empty_registrations_remove_a_file()
    {
        Content content = new();
        content.Replace("a.smolt", With(Goblin()));

        content.Replace("a.smolt", Registrations.Empty);

        Assert.Null(content.Monster("goblin"));
        Assert.Empty(content.MonsterIds);
    }

    [Fact]
    public void Ids_list_every_kind_once()
    {
        Content content = new();
        content.Replace("a.smolt", With(Goblin()));
        content.Replace("b.smolt", With(Goblin(), new MonsterKind("rat", "r", "", 3, 1, 1, null)));

        Assert.Equal(["goblin", "rat"], content.MonsterIds.Order());
    }

    [Fact]
    public void Latest_generator_wins()
    {
        Content content = new();
        GeneratorKind a = new(Function("level => nil"));
        GeneratorKind b = new(Function("level => nil"));
        content.Replace("a.smolt", Registrations.Empty with { Generator = a });
        content.Replace("b.smolt", Registrations.Empty with { Generator = b });

        Assert.Same(b, content.Generator);
    }
}
