using Smolt;
using Smolt.Runtime;

namespace Delve.Engine.Mods;

/// <summary>Runs a mod file's <c>fun test...()</c>s, set up as the game sets up mods.</summary>
public static class ModTests
{
    /// <param name="source">The file's text.</param>
    /// <param name="files">Every mod file by path, for the libraries it imports.</param>
    public static Task<TestResults> RunAsync(
        string source,
        IReadOnlyDictionary<string, string> files
    ) =>
        TestRunner.RunAsync(
            source,
            null,
            new TestOptions
            {
                Imports = ImportPolicy.Scripts,
                Prepare = smolt =>
                {
                    Registrar registrar = new();
                    registrar.Begin("(test)");
                    GameHost.Configure(smolt, registrar);
                    foreach ((string path, string text) in files)
                        smolt.AddScript(path, text);
                },
            }
        );
}
