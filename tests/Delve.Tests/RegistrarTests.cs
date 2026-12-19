using Delve.Engine;
using Delve.Engine.Mods;
using Smolt;
using Smolt.Tooling;

namespace Delve.Tests;

public class RegistrarTests
{
    private static (Registrations Registrations, string? Error) Register(string source)
    {
        Registrar registrar = new();
        SmoltLang smolt = new(TextWriter.Null, TextWriter.Null);
        GameHost.Configure(smolt, registrar);
        registrar.Begin("monsters/goblin.smolt");
        smolt.Run(source);
        Registrations registrations = registrar.End();
        return (registrations, smolt.Diagnostics.FirstOrDefault()?.Message);
    }

    [Fact]
    public void Monster_registers_kind_with_defaults()
    {
        (Registrations r, string? error) = Register(
            """monster("goblin", { glyph: "g", hp: 7, attack: 2, act: (me, world) => nil })"""
        );

        Assert.Null(error);
        MonsterKind goblin = r.Monsters["goblin"];
        Assert.Equal(
            ("g", 7, 2, 1, "white"),
            (goblin.Glyph, goblin.MaxHp, goblin.Attack, goblin.Speed, goblin.Colour)
        );
        Assert.NotNull(goblin.Act);
    }

    [Fact]
    public void Unknown_key_names_the_allowed_keys()
    {
        (_, string? error) = Register("""monster("goblin", { glyph: "g", hp: 7, atack: 2 })""");

        Assert.Equal(
            "monster expects a MonsterDefinition for definition, but MonsterDefinition has no 'atack'. Its keys: glyph, hp, colour, attack, speed, act.",
            error
        );
    }

    [Fact]
    public void Missing_key_is_named()
    {
        (_, string? error) = Register("""monster("goblin", { glyph: "g" })""");

        // Smolt 0.18.0 names a missing key by the .NET parameter ('Hp'), not as scripts write it.
        Assert.Equal(
            "monster expects a MonsterDefinition for definition, but no 'Hp' was given for MonsterDefinition.",
            error
        );
    }

    [Fact]
    public void Wrong_type_is_named()
    {
        (_, string? error) = Register("""monster("goblin", { glyph: "g", hp: "seven" })""");

        Assert.Equal(
            "monster expects a MonsterDefinition for definition, but definition.Hp is a string.",
            error
        );
    }

    [Fact]
    public void Act_must_be_a_function()
    {
        (_, string? error) = Register("""monster("goblin", { glyph: "g", hp: 7, act: 3 })""");

        Assert.Equal(
            "monster expects a MonsterDefinition for definition, but definition.Act is a number.",
            error
        );
    }

    [Fact]
    public void Glyph_is_one_character()
    {
        (_, string? error) = Register("""monster("goblin", { glyph: "gg", hp: 7 })""");

        Assert.Equal("monster \"goblin\": 'glyph' must be one character.", error);
    }

    [Fact]
    public void Speed_is_one_to_three()
    {
        (_, string? error) = Register("""monster("goblin", { glyph: "g", hp: 7, speed: 4 })""");

        Assert.Equal("monster \"goblin\": 'speed' must be from 1 to 3.", error);
    }

    [Fact]
    public void Item_generator_and_hooks_register()
    {
        (Registrations r, string? error) = Register(
            """
            item("potion", { name: "potion of healing", glyph: "!", colour: "red", onUse: (item, user, world) => true })
            generator({ generate: (level) => nil })
            on("kill", (monster, killer) => nil)
            """
        );

        Assert.Null(error);
        Assert.Equal("potion of healing", r.Items["potion"].Name);
        Assert.NotNull(r.Items["potion"].OnUse);
        Assert.NotNull(r.Generator);
        Assert.Equal("kill", Assert.Single(r.Hooks).Event);
    }

    [Fact]
    public void Unknown_event_names_the_events()
    {
        (_, string? error) = Register("""on("kil", () => nil)""");

        Assert.Equal(
            "on: there's no event 'kil'. Events: kill, enterLevel, turn, pickUp, death.",
            error
        );
    }

    [Fact]
    public void Item_needs_a_name()
    {
        (_, string? error) = Register("""item("potion", { glyph: "!" })""");

        Assert.Equal(
            "item expects a ItemDefinition for definition, but no 'Name' was given for ItemDefinition.",
            error
        );
    }

    [Fact]
    public void A_handler_must_be_a_function()
    {
        (_, string? error) = Register(
            """
            class Thing {}
            on("kill", Thing())
            """
        );

        Assert.Equal(
            "on: the handler for 'kill' must be a function, not a value of type instance.",
            error
        );
    }

    [Fact]
    public void An_inline_act_completes_world_members()
    {
        SmoltLang smolt = new(TextWriter.Null, TextWriter.Null);
        GameHost.Configure(smolt, new Registrar());
        string source = """monster("x", { glyph: "x", hp: 1, act: (me, world) => world. })""";
        int column = source.IndexOf("world. ", StringComparison.Ordinal) + "world.".Length + 1;

        CompletionResult result = smolt
            .LanguageServiceFor(source, "monsters/x.smolt")
            .GetCompletions(1, column);

        Assert.Contains(result.Items, i => i.Label == "player");
    }
}
