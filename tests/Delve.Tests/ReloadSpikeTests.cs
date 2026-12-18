using Smolt;
using Smolt.Runtime;

namespace Delve.Tests;

/// <summary>
/// What the mod runtime relies on Smolt for when a file is edited: settled before it was built.
/// </summary>
public class ReloadSpikeTests
{
    private static SmoltLang Create()
    {
        SmoltLang smolt = new(TextWriter.Null, TextWriter.Null);
        smolt.UseBuiltins(Builtins.Safe);
        smolt.Imports = ImportPolicy.Scripts;
        return smolt;
    }

    private static void RunOk(SmoltLang smolt, string source, string? path = null)
    {
        smolt.Run(SmoltLang.Compile(source, path));
        Assert.Empty(smolt.Diagnostics);
    }

    [Fact]
    public void Rerunning_a_file_replaces_its_functions()
    {
        SmoltLang smolt = Create();
        RunOk(smolt, "fun act() { return 1 }");
        RunOk(smolt, "fun act() { return 2 }");

        Assert.Equal(2, smolt.Call<int>("act"));
    }

    [Fact]
    public void Host_script_import_is_root_relative()
    {
        SmoltLang smolt = Create();
        smolt.AddScript("lib/ai", "fun f() { return 7 }");

        RunOk(
            smolt,
            "import \"lib/ai\" as ai\nlet r = ai.f()",
            HostScripts.Root + "/monsters/goblin.smolt"
        );

        Assert.Equal(7, smolt.GetGlobal<int>("r"));
    }

    [Fact]
    public void Changed_host_script_is_seen_by_the_next_run()
    {
        SmoltLang smolt = Create();
        string importer = "import \"lib/ai\" as ai\nlet r = ai.f()";
        smolt.AddScript("lib/ai", "fun f() { return 7 }");
        RunOk(smolt, importer);

        smolt.AddScript("lib/ai", "fun f() { return 8 }");
        RunOk(smolt, importer);

        Assert.Equal(8, smolt.GetGlobal<int>("r"));
    }

    [Fact]
    public void Script_function_stored_by_host_can_be_called_after_rerun()
    {
        SmoltLang smolt = Create();
        List<ScriptValue> stored = [];
        smolt.SetGlobal("keep", (Action<ScriptValue>)stored.Add);

        RunOk(smolt, "keep(() => 1)");
        RunOk(smolt, "keep(() => 2)");

        Assert.Equal(1, smolt.Call<int>(stored[0]));
        Assert.Equal(2, smolt.Call<int>(stored[1]));
    }
}
