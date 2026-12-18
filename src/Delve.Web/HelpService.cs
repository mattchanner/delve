using Delve.Engine.Mods;
using Smolt;
using Smolt.Runtime;
using Smolt.Tooling;

namespace Delve.Web;

/// <summary>
/// The editor's help for a mod file, answered as JSON: problems, completion, hover, signature
/// help and formatting. It sets Smolt up exactly as the game does (<see cref="GameHost"/>), with
/// the other mod files as host scripts, so what it offers is what a run allows. Lines and columns
/// count from 1, in UTF-16 units. It knows nothing of the browser, so tests use it directly.
/// </summary>
public sealed class HelpService
{
    private Dictionary<string, string> files = [];
    private int version;
    private (string Path, string Source, int Version)? helpFor;
    private LanguageService? help;

    /// <summary>The mod files by path, as JSON: the libraries a file imports are read from them.</summary>
    public void SetFiles(string filesJson)
    {
        files = WebJson.Files(filesJson);
        version++;
    }

    /// <summary>One file changed, as the editor sends it.</summary>
    public void SetFile(string path, string source)
    {
        files[path] = source;
        version++;
    }

    public string Check(string path, string source)
    {
        LanguageService service = HelpFor(path, source);
        IEnumerable<Diagnostic> found = service
            .Analysis.Diagnostics.Concat(service.GetImportDiagnostics())
            .Concat(service.GetNameDiagnostics());
        return WebJson.Write(
            new CheckResult([.. found.Select(Problem.Of)]),
            WebJson.Default.CheckResult
        );
    }

    public string Complete(string path, string source, int line, int column)
    {
        CompletionResult found = HelpFor(path, source).GetCompletions(line, column);
        return WebJson.Write(
            new CompleteResult(found.ReplaceStartColumn, found.Items),
            WebJson.Default.CompleteResult
        );
    }

    public string Hover(string path, string source, int line, int column) =>
        WebJson.Write(HelpFor(path, source).GetHover(line, column), WebJson.Default.HoverInfo);

    public string Signature(string path, string source, int line, int column) =>
        WebJson.Write(
            HelpFor(path, source).GetSignatureHelp(line, column),
            WebJson.Default.SignatureHelp
        );

    public string Format(string source) =>
        WebJson.Write(new FormatResult(Formatter.Format(source)), WebJson.Default.FormatResult);

    private LanguageService HelpFor(string path, string source)
    {
        if (help != null && helpFor == (path, source, version))
            return help;
        SmoltLang smolt = new(TextWriter.Null, TextWriter.Null);
        GameHost.Configure(smolt, new Registrar());
        foreach ((string other, string text) in files)
            if (other != path)
                smolt.AddScript(other, text);
        help = smolt.LanguageServiceFor(
            source,
            Path.GetFullPath(Path.Combine(HostScripts.Root, path))
        );
        helpFor = (path, source, version);
        return help;
    }
}
