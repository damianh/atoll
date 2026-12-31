using Atoll.Build.Diagnostics;

namespace Atoll.Cli.Output;

/// <summary>
/// Manages where command output goes. In JSON mode, everything written to <see cref="System.Console.Out"/> is
/// redirected to stderr for the lifetime of the scope so that stdout contains only the final JSON report.
/// </summary>
public sealed class CliOutputScope : IDisposable
{
    private readonly TextWriter? _originalOut;
    private readonly TextWriter? _jsonOut;

    /// <summary>
    /// Initializes a new scope.
    /// </summary>
    /// <param name="json">Whether the command was invoked with <c>--json</c>.</param>
    public CliOutputScope(bool json)
        : this(json, null)
    {
    }

    /// <summary>
    /// Initializes a new scope that writes the JSON report to <paramref name="jsonOutput"/> instead of stdout.
    /// </summary>
    /// <param name="json">Whether the command was invoked with <c>--json</c>.</param>
    /// <param name="jsonOutput">The destination for the JSON report, or <c>null</c> for stdout.</param>
    internal CliOutputScope(bool json, TextWriter? jsonOutput)
    {
        Json = json;
        if (json)
        {
            _originalOut = System.Console.Out;
            _jsonOut = jsonOutput ?? _originalOut;
            System.Console.SetOut(System.Console.Error);
        }
    }

    /// <summary>Gets whether JSON output is enabled.</summary>
    public bool Json { get; }

    /// <summary>
    /// Writes the final report: JSON to the original stdout in JSON mode, otherwise human-readable diagnostics.
    /// </summary>
    /// <param name="report">The report to write.</param>
    /// <param name="diagnostics">The diagnostics to print in human-readable mode.</param>
    public void Complete(CliReport report, IEnumerable<BuildDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(diagnostics);

        if (Json)
        {
            _jsonOut!.WriteLine(report.ToJson());
            _jsonOut.Flush();
            return;
        }

        WriteDiagnostics(System.Console.Out, diagnostics);
    }

    /// <summary>
    /// Writes diagnostics in a compiler-like, human-readable format including hints and help links.
    /// </summary>
    /// <param name="writer">The destination.</param>
    /// <param name="diagnostics">The diagnostics to write.</param>
    public static void WriteDiagnostics(TextWriter writer, IEnumerable<BuildDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(diagnostics);

        foreach (var diagnostic in diagnostics.Where(d => d.Severity != DiagnosticSeverity.Info).OrderByDescending(d => d.Severity))
        {
            writer.WriteLine("  " + diagnostic);
            if (diagnostic.Hint is not null)
            {
                writer.WriteLine("      hint: " + diagnostic.Hint);
            }

            if (diagnostic.HelpUrl is not null)
            {
                writer.WriteLine("      help: " + diagnostic.HelpUrl);
            }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_originalOut is not null)
        {
            System.Console.SetOut(_originalOut);
        }
    }
}
