using Smolt;

namespace Delve.Tests;

public class SmoltReferenceTests
{
    [Fact]
    public void Smolt_runs_from_the_package()
    {
        StringWriter output = new();
        StringWriter errors = new();
        SmoltLang smolt = new(output, errors);

        smolt.Run("print(1 + 2)");

        Assert.Equal("", errors.ToString());
        Assert.Equal("3" + Environment.NewLine, output.ToString());
    }
}
