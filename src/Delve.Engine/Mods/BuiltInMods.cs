using System.Reflection;

namespace Delve.Engine.Mods;

/// <summary>The game's own mods (the repository's mods/ folder), embedded in the engine.</summary>
public static class BuiltInMods
{
    private const string Prefix = "mods/";

    /// <summary>Each built-in file by path, such as <c>monsters/goblin.smolt</c>.</summary>
    public static IReadOnlyDictionary<string, string> Load()
    {
        Assembly assembly = typeof(BuiltInMods).Assembly;
        Dictionary<string, string> files = new(StringComparer.Ordinal);
        foreach (string name in assembly.GetManifestResourceNames())
        {
            string path = name.Replace('\\', '/');
            if (!path.StartsWith(Prefix, StringComparison.Ordinal))
                continue;
            using Stream stream = assembly.GetManifestResourceStream(name)!;
            using StreamReader reader = new(stream);
            files[path[Prefix.Length..]] = reader.ReadToEnd().ReplaceLineEndings("\n");
        }
        return files;
    }
}
