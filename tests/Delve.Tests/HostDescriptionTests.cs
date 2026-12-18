using Delve.Engine.Mods;
using Smolt;

namespace Delve.Tests;

public class HostDescriptionTests
{
    internal static string RepositoryRoot()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder != null && !File.Exists(Path.Combine(folder.FullName, "Delve.slnx")))
            folder = folder.Parent;
        return folder?.FullName
            ?? throw new InvalidOperationException("No Delve.slnx above the tests.");
    }

    [Fact]
    public void Smolt_host_json_is_current()
    {
        SmoltLang smolt = new(TextWriter.Null, TextWriter.Null);
        GameHost.Configure(smolt, new Registrar());
        string expected = smolt.DescribeHost().ReplaceLineEndings("\n");
        string path = Path.Combine(RepositoryRoot(), "smolt-host.json");

        if (Environment.GetEnvironmentVariable("DELVE_WRITE_HOST") == "1")
            File.WriteAllText(path, expected);

        Assert.True(
            File.Exists(path),
            "smolt-host.json is missing: run the tests with DELVE_WRITE_HOST=1."
        );
        Assert.Equal(expected, File.ReadAllText(path).ReplaceLineEndings("\n"));
    }
}
