using System.Text.Json;
using System.Text.Json.Serialization;
using Delve.Engine;
using Delve.Engine.Mods;
using Smolt;
using Smolt.Tooling;

namespace Delve.Web;

/// <param name="Line">1-based, or 0 when the problem isn't at one place.</param>
/// <param name="Severity">"error" or "warning".</param>
public sealed record Problem(int Line, int Column, int Length, string Message, string Severity)
{
    public static Problem Of(Diagnostic d) =>
        new(d.Line, d.Column, d.Length, d.Message, d.IsWarning ? "warning" : "error");
}

public sealed record CheckResult(IReadOnlyList<Problem> Problems);

/// <param name="From">The 1-based column the word being completed starts at.</param>
public sealed record CompleteResult(int From, IReadOnlyList<CompletionItem> Items);

public sealed record FormatResult(string Source);

public sealed record UpdateResult(IReadOnlyList<ModProblem> Problems, Frame Frame);

public sealed record ConsoleResult(string Output, Frame Frame);

public sealed record ErrorResult(string Error);

// Generated, as the browser's trimmed runtime can't serialize by reflection: camelCase names and
// enums by name.
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(CheckResult))]
[JsonSerializable(typeof(CompleteResult))]
[JsonSerializable(typeof(HoverInfo))]
[JsonSerializable(typeof(SignatureHelp))]
[JsonSerializable(typeof(FormatResult))]
[JsonSerializable(typeof(Frame))]
[JsonSerializable(typeof(UpdateResult))]
[JsonSerializable(typeof(ConsoleResult))]
[JsonSerializable(typeof(ErrorResult))]
[JsonSerializable(typeof(Dictionary<string, string>))]
internal sealed partial class WebJson : JsonSerializerContext
{
    public static string Write<T>(
        T? value,
        System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type
    ) => value == null ? "null" : JsonSerializer.Serialize(value, type);

    public static Dictionary<string, string> Files(string json) =>
        JsonSerializer.Deserialize(json, Default.DictionaryStringString) ?? [];
}
